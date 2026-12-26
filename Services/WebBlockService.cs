using Avalonia.Platform;
using Microsoft.Win32;
using SBtools.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SBtools.Services;

/// <summary>
/// 「限制浏览器访问网页」：
///   本地启动一个 HTTP/HTTPS 拦截代理（127.0.0.1:18899，自签根证书 + 按域名签发叶子证书做 TLS 终止），
///   只给浏览器配置代理（Chrome/Edge/Brave/Vivaldi 走策略注册表，Firefox 走 user.js）→
///   浏览器打开任何网页都会被 302 跳转到 http://127.0.0.1:18899/ 的拦截页。
///   不改系统代理，微信等其它程序完全不受影响。
/// 需要管理员权限（写策略注册表 + 安装根证书到本机受信任根）。
/// </summary>
public static class WebBlockService
{
    public const int ProxyPort = 18899;
    private const string LogTag = "网页限制";
    private const string CertSubject = "CN=Vael Web Block Root CA";
    private const string CertPassword = "vael-webblock";

    private static string CertFile => Path.Combine(ConfigManager.AppDataDir, "webblock-ca.pfx");

    private static TcpListener? _listener;
    private static CancellationTokenSource? _cts;
    private static X509Certificate2? _root;
    private static readonly Dictionary<string, X509Certificate2> _leafCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _leafLock = new();
    private static byte[]? _leftPng, _titleJpg;
    private static volatile bool _running;

    public static bool IsRunning => _running;

    public static bool IsAdmin()
    {
        try
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            var p = new System.Security.Principal.WindowsPrincipal(id);
            return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    // ============================================================
    // 开关
    // ============================================================
    public static async Task<(bool ok, string message)> EnableAsync()
    {
        if (!OperatingSystem.IsWindows()) return (false, "仅支持 Windows");
        if (!IsAdmin()) return (false, "需要管理员权限：请以管理员身份运行 Vael 后再开启");

        try
        {
            // 清掉旧版（防火墙方案）可能残留的规则，避免挡住代理
            await RemoveLegacyFirewallRulesAsync();

            EnsureServer();
            var root = GetRootCert();
            var installed = InstallRootCert(root, out var err);
            if (!installed) LogService.Log($"根证书安装失败: {err}", LogTag);

            ApplyChromiumProxy();
            ApplyFirefoxProxy();

            EnsureHelper(); // ★ 起一个后台守护进程：主程序退出后仍然提供拦截页（否则浏览器只会看到"代理服务器"报错）

            LogService.Log($"网页限制已开启：本地拦截服务 127.0.0.1:{ProxyPort}，已为浏览器配置代理（含后台守护）", LogTag);
            return (true, "已开启：浏览器访问网页会跳转到拦截页（微信等不受影响）");
        }
        catch (Exception ex)
        {
            LogService.Log($"网页限制开启失败: {ex.Message}", LogTag);
            return (false, $"开启失败：{ex.Message}");
        }
    }

    public static async Task<(bool ok, string message)> DisableAsync()
    {
        if (!IsAdmin()) return (false, "需要管理员权限：请以管理员身份运行 Vael 后再关闭");
        try
        {
            RemoveChromiumProxy();
            RemoveFirefoxProxy();
            RemoveRootCert();
            StopServer();
            await RemoveLegacyFirewallRulesAsync();
            LogService.Log("网页限制已关闭：已移除浏览器代理配置与根证书", LogTag);
            return (true, "已关闭：浏览器恢复正常访问");
        }
        catch (Exception ex)
        {
            return (false, $"关闭失败：{ex.Message}");
        }
    }

    /// <summary>程序启动时：若配置为开启，则把本地拦截服务重新跑起来（浏览器代理与证书仍在）</summary>
    public static void StartIfEnabled()
    {
        try
        {
            if (!ConfigManager.Instance.BrowserBlockEnabled) return;
            EnsureServer();
            EnsureHelper();
            if (IsAdmin())
            {
                try { InstallRootCert(GetRootCert(), out _); } catch { }
            }
        }
        catch (Exception ex) { LogService.Log($"恢复网页限制服务失败: {ex.Message}", LogTag); }
    }

    /// <summary>预览拦截页：启动本地服务并在默认浏览器打开（不开启代理、不影响其它程序）</summary>
    public static void Preview()
    {
        try
        {
            EnsureServer();
            var url = $"http://127.0.0.1:{ProxyPort}/";
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS()) Process.Start("open", url);
            else Process.Start("xdg-open", url);
        }
        catch (Exception ex) { LogService.Log($"预览拦截页失败: {ex.Message}", LogTag); }
    }

    // ============================================================
    // 后台守护进程（主程序退出后继续提供拦截页）
    // ============================================================
    /// <summary>启动同一个 exe/dll 的 --webblock-helper 模式；内部有单实例 Mutex，重复调用无副作用</summary>
    public static void EnsureHelper()
    {
        try
        {
            var exe = Environment.ProcessPath ?? "";
            if (string.IsNullOrEmpty(exe)) return;
            var dll = typeof(WebBlockService).Assembly.Location;
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(dll) ?? AppContext.BaseDirectory,
            };
            if (exe.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase) || exe.EndsWith("dotnet", StringComparison.OrdinalIgnoreCase))
                psi.Arguments = $"\"{dll}\" --webblock-helper";
            else
                psi.Arguments = "--webblock-helper";
            Process.Start(psi);
            LogService.Log("网页限制后台守护进程已拉起", LogTag);
        }
        catch (Exception ex) { LogService.Log($"启动网页限制后台守护失败: {ex.Message}", LogTag); }
    }

    /// <summary>后台守护模式：主程序在听 → 等它退出；端口空了 → 自己监听；配置关了 → 退出</summary>
    public static void RunHelperMode()
    {
        using var mtx = new Mutex(true, "Vael_WebBlockHelper_Mutex", out bool created);
        if (!created) return;

        LogService.Log("网页限制后台守护已启动", LogTag);
        bool serving = false;
        try
        {
            while (IsBlockEnabledOnDisk())
            {
                if (!serving)
                {
                    bool busy;
                    try
                    {
                        using var c = new System.Net.Sockets.TcpClient();
                        busy = c.ConnectAsync("127.0.0.1", ProxyPort).Wait(200);
                    }
                    catch { busy = false; }

                    if (!busy)
                    {
                        try { EnsureServer(); serving = true; LogService.Log("网页限制后台守护已接管监听 127.0.0.1:" + ProxyPort, LogTag); }
                        catch { }
                    }
                }
                Thread.Sleep(500);
            }
        }
        catch (Exception ex) { LogService.Log($"网页限制后台守护异常: {ex.Message}", LogTag); }
        finally
        {
            if (serving) StopServer();
            LogService.Log("网页限制后台守护已退出", LogTag);
        }
    }

    /// <summary>从磁盘直接读配置（守护进程里 ConfigManager 是启动时快照，不会随主程序改动刷新）</summary>
    private static bool IsBlockEnabledOnDisk()
    {
        try
        {
            var p = Path.Combine(ConfigManager.AppDataDir, "config.json");
            if (!File.Exists(p)) return false;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
            if (doc.RootElement.TryGetProperty("BrowserBlockEnabled", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True) return true;
            return false;
        }
        catch { return false; }
    }

    public static void StartServerForHelper() => EnsureServer();
    public static void StopServerForHelper() => StopServer();

    // ============================================================
    // 本地拦截服务（HTTP + HTTPS MITM）
    // ============================================================
    private static void EnsureServer()
    {
        if (_running) return;

        if (_leftPng == null) _leftPng = ReadAsset("avares://SBtools/Assets/webblock-left.png");
        if (_titleJpg == null) _titleJpg = ReadAsset("avares://SBtools/Assets/webblock-title.jpg");

        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Loopback, ProxyPort);
        _listener.Start();
        _running = true;
        _ = Task.Run(AcceptLoopAsync);
        LogService.Log($"本地拦截服务已启动: http://127.0.0.1:{ProxyPort}/", LogTag);
    }

    private static void StopServer()
    {
        _running = false;
        try { _listener?.Stop(); } catch { }
        _listener = null;
        try { _cts?.Cancel(); } catch { }
    }

    private static byte[]? ReadAsset(string uri)
    {
        try
        {
            using var s = AssetLoader.Open(new Uri(uri));
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
        catch { }
        // 无 Avalonia 的守护进程里 AssetLoader 不可用 → 读 EmbeddedResource 兜底
        try
        {
            var name = uri[(uri.LastIndexOf('/') + 1)..];
            using var s = typeof(WebBlockService).Assembly.GetManifestResourceStream(name);
            if (s != null)
            {
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }
        catch { }
        return null;
    }

    private static async Task AcceptLoopAsync()
    {
        while (_running && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync();
                _ = Task.Run(() => HandleClientAsync(client));
            }
            catch
            {
                if (!_running) break;
                await Task.Delay(100);
            }
        }
    }

    private static async Task HandleClientAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                var head = await ReadHeadAsync(stream);
                if (head == null) return;

                var firstLine = head.Split('\n')[0].Trim();
                var parts = firstLine.Split(' ');
                if (parts.Length < 2) return;
                var method = parts[0].ToUpperInvariant();
                var target = parts[1];

                if (method == "CONNECT")
                {
                    // HTTPS：TLS 终止后回 302，让浏览器跳到本地拦截页
                    var host = target.Split(':')[0];
                    await WriteAsciiAsync(stream, "HTTP/1.1 200 Connection Established\r\n\r\n");
                    using var ssl = new SslStream(stream, false, (_, _, _, _) => true);
                    try
                    {
                        await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                        {
                            ServerCertificate = GetLeafCert(host),
                            ClientCertificateRequired = false,
                            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                        });
                        var inner = await ReadHeadAsync(ssl);
                        if (inner != null)
                            await WriteAsciiAsync(ssl, RedirectResponse());
                    }
                    catch { }
                    return;
                }

                // 普通 HTTP 代理请求 / 直连本地拦截页
                var path = ExtractPath(target);
                if (IsOwnRequest(target))
                {
                    await ServeAsync(stream, path);
                }
                else if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    // 代理转发的绝对 URL → 统一 302 到拦截页
                    await WriteAsciiAsync(stream, RedirectResponse());
                }
                else if (path.StartsWith("/"))
                {
                    // 直连本机拦截页（origin-form）
                    await ServeAsync(stream, path);
                }
                else
                {
                    await WriteAsciiAsync(stream, RedirectResponse());
                }
            }
        }
        catch { }
    }

    private static bool IsOwnRequest(string target)
    {
        try
        {
            if (target.StartsWith("/")) return true;
            if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                var u = new Uri(target);
                return u.IsLoopback && u.Port == ProxyPort;
            }
        }
        catch { }
        return false;
    }

    private static string ExtractPath(string target)
    {
        try
        {
            if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return new Uri(target).AbsolutePath;
        }
        catch { }
        var q = target.IndexOf('?');
        return q >= 0 ? target[..q] : target;
    }

    private static string RedirectResponse() =>
        $"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{ProxyPort}/\r\nContent-Length: 0\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";

    private static async Task ServeAsync(NetworkStream stream, string path)
    {
        var p = (path.Split('?')[0] ?? "/").ToLowerInvariant();
        if (p == "/left.png" && _leftPng != null)
            await WriteResponseAsync(stream, 200, "image/png", _leftPng);
        else if ((p == "/title.jpg" || p == "/favicon.jpg" || p == "/favicon.ico") && _titleJpg != null)
            await WriteResponseAsync(stream, 200, "image/jpeg", _titleJpg);
        else if (p == "/" || p == "/block" || p == "/index.html")
            await WriteResponseAsync(stream, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(BlockHtml));
        else
            await WriteResponseAsync(stream, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("not found"));
    }

    private static async Task WriteResponseAsync(NetworkStream s, int code, string type, byte[] body)
    {
        var head = $"HTTP/1.1 {code} {(code == 200 ? "OK" : "Not Found")}\r\n" +
                   $"Content-Type: {type}\r\nContent-Length: {body.Length}\r\n" +
                   "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        await WriteAsciiAsync(s, head);
        await s.WriteAsync(body);
        await s.FlushAsync();
    }

    private static async Task WriteAsciiAsync(Stream s, string text)
    {
        var b = Encoding.ASCII.GetBytes(text);
        await s.WriteAsync(b);
        await s.FlushAsync();
    }

    private static async Task<string?> ReadHeadAsync(Stream s)
    {
        var buf = new byte[4096];
        var sb = new StringBuilder();
        while (sb.Length < 32768)
        {
            int n;
            try { n = await s.ReadAsync(buf.AsMemory(0, buf.Length)); }
            catch { break; }
            if (n <= 0) break;
            sb.Append(Encoding.ASCII.GetString(buf, 0, n));
            if (sb.ToString().Contains("\r\n\r\n")) break;
        }
        return sb.Length > 0 ? sb.ToString() : null;
    }

    // ============================================================
    // 拦截页 HTML（左 33% 图；右侧英文大标题 + 中文小字；favicon = jpg；无底部提示）
    // ============================================================
    private const string BlockHtml = """
<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>网页访问功能已被管理员禁用</title>
<link rel="icon" type="image/jpeg" href="/favicon.jpg">
<link rel="shortcut icon" href="/favicon.jpg">
<style>
  *{box-sizing:border-box}
  html,body{height:100%}
  body{margin:0;background:#0e1116;color:#f4f7fa;
       font-family:"Segoe UI","Microsoft YaHei","PingFang SC",system-ui,sans-serif;
       display:flex;align-items:center;justify-content:center;padding:4vh 5vw}
  .wrap{display:flex;align-items:center;gap:4vw;width:min(1280px,100%)}
  .left{flex:0 0 33%;max-width:33%;display:flex;justify-content:center}
  .left img{width:100%;max-width:420px;height:auto;display:block}
  .right{flex:1;min-width:0}
  h1{margin:0 0 20px;font-size:clamp(34px,4.6vw,68px);line-height:1.14;font-weight:700;letter-spacing:-0.6px}
  .zh{margin:0;font-size:clamp(15px,1.4vw,22px);color:#9aa6b2}
  @media (max-width:760px){.wrap{flex-direction:column;gap:4vh}.left{flex:none;max-width:70%}}
</style>
</head>
<body>
<main class="wrap">
  <div class="left"><img src="/left.png" alt=""></div>
  <div class="right">
    <h1>Web access has been disabled by your administrator</h1>
    <p class="zh">网页访问功能已被管理员禁用</p>
  </div>
</main>
</body>
</html>
""";

    // ============================================================
    // 根证书 / 叶子证书
    // ============================================================
    private static X509Certificate2 GetRootCert()
    {
        if (_root != null) return _root;
        try
        {
            if (File.Exists(CertFile))
            {
                var c = new X509Certificate2(File.ReadAllBytes(CertFile), CertPassword,
                    X509KeyStorageFlags.Exportable | X509KeyStorageFlags.MachineKeySet);
                if (c.NotAfter > DateTime.Now.AddDays(30) && c.Subject.Contains("Vael Web Block"))
                {
                    _root = c;
                    return c;
                }
            }
        }
        catch { }

        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(CertSubject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
        var created = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(5));

        try
        {
            Directory.CreateDirectory(ConfigManager.AppDataDir);
            File.WriteAllBytes(CertFile, created.Export(X509ContentType.Pfx, CertPassword));
        }
        catch { }

        var pfx = created.Export(X509ContentType.Pfx, CertPassword);
        _root = new X509Certificate2(pfx, CertPassword, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.MachineKeySet);
        LogService.Log("已生成网页拦截根证书", LogTag);
        return _root;
    }

    private static X509Certificate2 GetLeafCert(string host)
    {
        lock (_leafLock)
        {
            if (_leafCache.TryGetValue(host, out var cached) && cached.NotAfter > DateTime.Now.AddDays(1))
                return cached;

            var root = GetRootCert();
            using var rsa = RSA.Create(2048);
            var req = new CertificateRequest($"CN={host}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            if (IPAddress.TryParse(host, out var ip)) san.AddIpAddress(ip);
            else san.AddDnsName(host);
            req.CertificateExtensions.Add(san.Build());
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(
                X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
            req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));

            var serial = new byte[16];
            RandomNumberGenerator.Fill(serial);
            using var leaf = req.Create(root, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(365), serial);
            var withKey = leaf.CopyWithPrivateKey(rsa);
            var pfx = withKey.Export(X509ContentType.Pfx, CertPassword);
            var cert = new X509Certificate2(pfx, CertPassword, X509KeyStorageFlags.Exportable);
            _leafCache[host] = cert;
            return cert;
        }
    }

    private static bool InstallRootCert(X509Certificate2 root, out string err)
    {
        err = "";
        try
        {
            using var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadWrite);
            var found = store.Certificates.Find(X509FindType.FindByThumbprint, root.Thumbprint, false);
            if (found.Count == 0) store.Add(root);
            return true;
        }
        catch (Exception ex) { err = ex.Message; return false; }
    }

    private static void RemoveRootCert()
    {
        try
        {
            using var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadWrite);
            var list = store.Certificates.Find(X509FindType.FindBySubjectDistinguishedName, CertSubject, false);
            foreach (var c in list) store.Remove(c);
        }
        catch { }
    }

    // ============================================================
    // 浏览器代理配置（只配浏览器，不改系统代理）
    // ============================================================
    private static readonly string[] ChromiumPolicyPaths =
    {
        @"SOFTWARE\Policies\Google\Chrome",
        @"SOFTWARE\Policies\Microsoft\Edge",
        @"SOFTWARE\Policies\BraveSoftware\Brave",
        @"SOFTWARE\Policies\Vivaldi",
        @"SOFTWARE\Policies\Opera Software\Opera Stable",
    };

    private static void ApplyChromiumProxy()
    {
        foreach (var keyPath in ChromiumPolicyPaths)
        {
            try
            {
                using var k = Registry.LocalMachine.CreateSubKey(keyPath);
                if (k == null) continue;
                k.SetValue("ProxyMode", "fixed_servers", RegistryValueKind.String);
                k.SetValue("ProxyServer", $"127.0.0.1:{ProxyPort}", RegistryValueKind.String);
            }
            catch (Exception ex) { LogService.Log($"写浏览器代理策略失败 [{keyPath}]: {ex.Message}", LogTag); }
        }
    }

    private static void RemoveChromiumProxy()
    {
        foreach (var keyPath in ChromiumPolicyPaths)
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(keyPath, writable: true);
                if (k == null) continue;
                if ((k.GetValue("ProxyMode") as string) == "fixed_servers") k.DeleteValue("ProxyMode", false);
                if ((k.GetValue("ProxyServer") as string) == $"127.0.0.1:{ProxyPort}") k.DeleteValue("ProxyServer", false);
            }
            catch { }
        }
    }

    private const string FxMarker = "// Vael web block";
    private static string FxUserJs => $"""
{FxMarker} — 限制浏览器访问网页（Vael 自动写入，关闭限制时删除）
user_pref("network.proxy.type", 1);
user_pref("network.proxy.http", "127.0.0.1");
user_pref("network.proxy.http_port", {ProxyPort});
user_pref("network.proxy.ssl", "127.0.0.1");
user_pref("network.proxy.ssl_port", {ProxyPort});
user_pref("network.proxy.no_proxies_on", "");
user_pref("security.enterprise_roots.enabled", true);
""";

    private static IEnumerable<string> FirefoxProfiles()
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Mozilla", "Firefox", "Profiles");
        if (!Directory.Exists(baseDir)) yield break;
        foreach (var d in Directory.GetDirectories(baseDir))
            if (File.Exists(Path.Combine(d, "prefs.js"))) yield return d;
    }

    private static void ApplyFirefoxProxy()
    {
        foreach (var dir in FirefoxProfiles())
        {
            try
            {
                var userJs = Path.Combine(dir, "user.js");
                var backup = Path.Combine(dir, "user.js.vael-backup");
                if (File.Exists(userJs) && !File.ReadAllText(userJs).Contains(FxMarker))
                {
                    if (!File.Exists(backup)) File.Copy(userJs, backup, true);
                }
                File.WriteAllText(userJs, FxUserJs);
            }
            catch (Exception ex) { LogService.Log($"写 Firefox 代理配置失败: {ex.Message}", LogTag); }
        }
    }

    private static void RemoveFirefoxProxy()
    {
        foreach (var dir in FirefoxProfiles())
        {
            try
            {
                var userJs = Path.Combine(dir, "user.js");
                if (File.Exists(userJs) && File.ReadAllText(userJs).Contains(FxMarker))
                {
                    var backup = Path.Combine(dir, "user.js.vael-backup");
                    if (File.Exists(backup)) File.Move(backup, userJs, true);
                    else File.Delete(userJs);
                }
            }
            catch { }
        }
    }

    // 旧版（防火墙方案）的规则清理，避免残留挡住代理
    private static Task RemoveLegacyFirewallRulesAsync()
    {
        return Task.Run(() =>
        {
            var names = new[]
            {
                "msedge", "chrome", "firefox", "brave", "opera", "vivaldi", "360se", "360chrome",
                "QQBrowser", "sogouexplorer", "uc", "2345explorer", "maxthon", "iexplore",
                "quark", "liebao", "theworld",
            };
            foreach (var n in names)
            {
                try
                {
                    var psi = new ProcessStartInfo("netsh", $"advfirewall firewall delete rule name=\"Vael-WebBlock-{n}\"")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };
                    using var p = Process.Start(psi);
                    p?.WaitForExit(3000);
                }
                catch { }
            }
        });
    }
}
