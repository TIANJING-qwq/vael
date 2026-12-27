using SBtools.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Updatum;

namespace SBtools.Services;

/// <summary>
/// 自动更新服务（单例）。检查用 Updatum，下载走自定义 HttpClient，
/// 更新方式是 ZIP 自替换（不调用 Inno 安装程序）。
/// </summary>
public sealed class UpdateService
{
    private static readonly Lazy<UpdateService> _lazy = new(() => new UpdateService());
    public static UpdateService Instance => _lazy.Value;

    private const string GithubOwner = "TIANJING-qwq";
    private const string GithubRepo  = "Vael";

    private readonly UpdatumManager _updater;
    private bool _initialized;

    private CancellationTokenSource? _downloadCts;
    private System.Timers.Timer? _autoCheckTimer;

    /// <summary>下载完成后暂存的更新目录（持久化，供「手动安装」使用）。</summary>
    private static readonly string PendingDir =
        Path.Combine(ConfigManager.AppDataDir, "pending_update");

    public event Action<int>? DownloadProgressChanged;
    public event Action<string>? DownloadSpeedChanged;
    public event Action<bool>? DownloadCompleted;
    /// <summary>开始一次更新下载（主界面底部进度条显示用）</summary>
    public event Action? DownloadStarted;
    public event Action<bool>? InstallCompleted;
    public event Action? DownloadCancelled;

    /// <summary>定时自动检查完成（是否有新版本），供主窗口后台自动更新使用。</summary>
    public event Action<bool>? AutoCheckCompleted;

    public string CurrentVersion => _updater.CurrentVersion.ToString();
    public string? LatestVersion  => _updater.LatestRelease?.TagName?.TrimStart('v') ?? _webLatestTag?.TrimStart('v');

    // ★ GitHub API 未登录时 60 次/小时（共享出口 IP 很容易 403 rate limit）→
    //   用 github.com/releases/latest 的 302 跳转拿 tag，再按 CI 的固定命名拼安装包地址。
    //   这条网页通道不受 API 限流影响。
    private string? _webLatestTag;          // 形如 "v0.7.1"
    private string? _webChangelog;          // 网页通道（Atom）拿到的本版更新说明
    public bool UsedWebFallback { get; private set; }

    /// <summary>最近一次操作失败的原因（空 = 无错误）。</summary>
    public string? LastError { get; private set; }

    /// <summary>是否存在已下载、待安装的更新。</summary>
    public bool HasPendingUpdate =>
        Directory.Exists(PendingDir) && File.Exists(PendingExePath);

    /// <summary>清理旧版 ZIP 方案遗留的待安装包（Windows 已改用安装器）</summary>
    public void CleanupPendingUpdate()
    {
        try
        {
            if (Directory.Exists(PendingDir)) Directory.Delete(PendingDir, true);
        }
        catch { }
    }

    /// <summary>待安装更新的主程序路径（Windows 为 SBtools.exe，其它平台无扩展名）。</summary>
    private static string PendingExeName => OperatingSystem.IsWindows() ? "SBtools.exe" : "SBtools";

    private static string PendingExePath => Path.Combine(PendingDir, PendingExeName);

    /// <summary>当前运行时标识，用来挑选对应平台的更新包。</summary>
    public static string CurrentRuntimeId()
    {
        var arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture;
        if (OperatingSystem.IsWindows()) return arch == System.Runtime.InteropServices.Architecture.Arm64 ? "win-arm64" : "win-x64";
        if (OperatingSystem.IsLinux())   return arch == System.Runtime.InteropServices.Architecture.Arm64 ? "linux-arm64" : "linux-x64";
        if (OperatingSystem.IsMacOS())   return arch == System.Runtime.InteropServices.Architecture.Arm64 ? "osx-arm64" : "osx-x64";
        return "win-x64";
    }

    private UpdateService()
    {
        _updater = new UpdatumManager(GithubOwner, GithubRepo)
        {
            // ★ 只匹配 ZIP（忽略 Setup.exe）
            // ★ 按当前平台过滤；DownloadAsync 里还会再精确匹配一次 RID
            AssetRegexPattern = @$"Vael.*{CurrentRuntimeId()}.*\.zip$",
            DownloadProgressUpdateFrequencySeconds = 0.3,
        };
    }

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        LogService.Log($"更新服务已初始化，当前版本 {CurrentVersion}", "更新");
    }

    public void CheckQuietly()
    {
        try
        {
            LogService.Log("启动自动检查更新...", "更新");
            _ = CheckForUpdatesAsync();
        }
        catch (Exception ex)
        {
            LogService.Log($"自动检查失败: {ex.Message}", "更新");
        }
    }

    public async Task<bool> CheckForUpdatesAsync(bool force = false)
    {
        try
        {
            var hasUpdate = await _updater.CheckForUpdatesAsync();

            // ★ 下载/安装进行中：直接返回，避免并发触发第二条更新流程
            if (Busy)
            {
                LogService.Log("更新流程进行中，跳过本次检查", "更新");
                return false;
            }

            // 强制测试模式：忽略库内比较，视为有更新
            if (force && !hasUpdate && !string.IsNullOrEmpty(LatestVersion))
            {
                LogService.Log($"强制测试更新：忽略版本比较（远端 {LatestVersion}）", "更新");
                hasUpdate = true;
            }

            // ★ 版本守卫：不信库内部比较，自行比较一次（杜绝"已是最新还更新"）
            if (hasUpdate && !force &&
                Version.TryParse((LatestVersion ?? "").TrimStart('v', 'V'), out var latest) &&
                Version.TryParse(CurrentVersion, out var cur) &&
                latest <= cur)
            {
                LogService.Log($"忽略非更新版本: {LatestVersion} <= {CurrentVersion}", "更新");
                return false;
            }

            if (hasUpdate)
                LogService.Log($"发现新版本: {LatestVersion}", "更新");
            else
                LogService.Log("当前已是最新版本", "更新");

            return hasUpdate;
        }
        catch (Exception ex)
        {
            LogService.Log($"检查更新失败（GitHub API）: {ex.Message}", "更新");
            return await CheckForUpdatesViaWebAsync(force);
        }
    }

    /// <summary>用 GitHub 网页通道（releases/latest 的 302）拿最新 tag，绕开 API 限流</summary>
    public async Task<string?> GetLatestTagViaWebAsync()
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Vael-Updater");
            using var resp = await http.GetAsync($"https://github.com/{GithubOwner}/{GithubRepo}/releases/latest");
            if ((int)resp.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var loc = resp.Headers.Location?.ToString() ?? "";
                var i = loc.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
                if (i >= 0)
                {
                    var tag = Uri.UnescapeDataString(loc[(i + 5)..]).Trim('/');
                    if (tag.Length > 0) return tag;
                }
            }
            LogService.Log($"网页通道未拿到最新 tag（HTTP {(int)resp.StatusCode}）", "更新");
        }
        catch (Exception ex) { LogService.Log($"网页通道获取最新版本失败: {ex.Message}", "更新"); }
        return null;
    }

    /// <summary>API 限流时的兜底检查：网页通道 tag → 与当前版本比较</summary>
    private async Task<bool> CheckForUpdatesViaWebAsync(bool force)
    {
        try
        {
            var tag = await GetLatestTagViaWebAsync();
            if (string.IsNullOrEmpty(tag)) { LogService.Log("兜底通道也失败：无法获取最新版本", "更新"); return false; }

            var ver = tag.TrimStart('v', 'V');
            _webLatestTag = tag;
            UsedWebFallback = true;

            // 顺手用 Atom feed 拿本版更新说明（也给更新弹窗用）
            try
            {
                var list = await GetOnlineChangelogViaAtomAsync(5);
                var m = list.FirstOrDefault(r => r.Tag == ver || "v" + r.Tag == tag);
                if (!string.IsNullOrEmpty(m.Body)) _webChangelog = m.Body;
            }
            catch { }

            if (!Version.TryParse(ver, out var latest) || !Version.TryParse(CurrentVersion, out var cur))
            {
                LogService.Log($"兜底通道：版本号无法比较（远端 {tag} / 本地 {CurrentVersion}）", "更新");
                return false;
            }

            var hasUpdate = latest > cur || force;
            LogService.Log($"兜底通道（GitHub 网页跳转）检测到最新 {tag} → " + (hasUpdate ? "有更新" : "已是最新"), "更新");
            return hasUpdate;
        }
        catch (Exception ex)
        {
            LogService.Log($"兜底检查更新失败: {ex.Message}", "更新");
            return false;
        }
    }

    /// <summary>Releases Atom feed → (tag, 纯文本说明)，API 限流时用于版本日志/更新说明</summary>
    private async Task<System.Collections.Generic.List<(string Tag, string Body)>> GetOnlineChangelogViaAtomAsync(int count)
    {
        var result = new System.Collections.Generic.List<(string, string)>();
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Vael-Updater");
            var xml = await http.GetStringAsync($"https://github.com/{GithubOwner}/{GithubRepo}/releases.atom");
            var doc = System.Xml.Linq.XDocument.Parse(xml);
            System.Xml.Linq.XNamespace ns = "http://www.w3.org/2005/Atom";
            foreach (var e in doc.Root!.Elements(ns + "entry").Take(count))
            {
                var tag = e.Element(ns + "title")?.Value?.Trim() ?? "?";
                if (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase)) tag = tag[1..];
                var html = e.Element(ns + "content")?.Value ?? "";
                result.Add((tag, ToPlainChangelog(HtmlToText(html))));
            }
        }
        catch (Exception ex) { LogService.Log($"网页通道版本日志获取失败: {ex.Message}", "更新"); }
        return result;
    }

    /// <summary>极简 HTML → 纯文本（Atom entry 的 content 是 HTML）</summary>
    private static string HtmlToText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var s = html.Replace("\r\n", "\n");
        s = System.Text.RegularExpressions.Regex.Replace(s, "<br\\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, "</(p|li|div|h[1-6]|ul|ol|pre)>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", "");
        return System.Net.WebUtility.HtmlDecode(s);
    }

    /// <summary>
    /// GitHub Release 正文是 Markdown，首页「本次更新」卡片和更新页时间线用纯 TextBlock 显示 →
    /// 这里去掉 ## 标题/加粗/反引号等标记，列表项统一成「• 」，避免把 "## 修复 **xxx**" 原文亮出来。
    /// </summary>
    public static string ToPlainChangelog(string? md)
    {
        if (string.IsNullOrWhiteSpace(md)) return "";
        var sb = new StringBuilder();
        foreach (var raw in md.Replace("\r\n", "\n").Split('\n'))
        {
            var l = raw.TrimEnd();
            if (l.StartsWith("### ")) l = l[4..];
            else if (l.StartsWith("## ")) l = l[3..];
            else if (l.StartsWith("# ")) l = l[2..];
            else if (l.StartsWith("- ") || l.StartsWith("* ")) l = "• " + l[2..];
            else if (l.StartsWith("> ")) l = l[2..];
            l = l.Replace("**", "").Replace("__", "").Replace("`", "").Replace("~~", "");
            sb.AppendLine(l);
        }
        var text = sb.ToString();
        while (text.Contains("\n\n\n")) text = text.Replace("\n\n\n", "\n\n");
        return text.Trim();
    }

    /// <summary>获取 GitHub Releases 在线版本日志（tag, 正文），失败返回空</summary>
    public async Task<System.Collections.Generic.List<(string Tag, string Body)>> GetOnlineChangelogAsync(int count = 10)
    {
        var result = new System.Collections.Generic.List<(string, string)>();
        try
        {
            string json;
            using (var http = new HttpClient())
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Vael-Updater");
                http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                http.Timeout = TimeSpan.FromSeconds(20);
                json = await http.GetStringAsync(
                    $"https://api.github.com/repos/{GithubOwner}/{GithubRepo}/releases?per_page={count}");
            }
            foreach (var rel in Newtonsoft.Json.Linq.JArray.Parse(json))
            {
                var tag = (string?)rel["tag_name"] ?? "?";
                var body = ToPlainChangelog((string?)rel["body"] ?? "");
                if (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase)) tag = tag[1..];
                result.Add((tag, body));
            }
        }
        catch (Exception ex) { LogService.Log($"在线版本日志获取失败: {ex.Message}", "更新"); }

        // ★ API 限流兜底：Releases Atom feed（无需 API 额度）
        if (result.Count == 0)
        {
            result = await GetOnlineChangelogViaAtomAsync(count);
            if (result.Count > 0) LogService.Log($"在线版本日志改用网页通道（Atom）获取: {result.Count} 条", "更新");
        }
        return result;
    }

    // ============================================================
    // ★ 更新线路：自动检测最佳线路（直连 / 各 gh-proxy 镜像）
    // ============================================================
    public static readonly (string Name, string Prefix)[] LineCandidates =
    {
        ("直连", ""),
        ("gh-proxy.com", "https://gh-proxy.com/"),
        ("gh-proxy.org", "https://gh-proxy.org/"),
        ("v4.gh-proxy.org", "https://v4.gh-proxy.org/"),
        ("v6.gh-proxy.org", "https://v6.gh-proxy.org/"),
    };

    /// <summary>最近一次线路测速结果（Ms = 首字节延迟；MBps = 实测下载速度，0 表示失败）</summary>
    public System.Collections.Generic.List<(string Name, string Prefix, int Ms, double MBps)> LastLineResults { get; private set; } = new();

    /// <summary>最近一次检测出的最快线路名</summary>
    public string? BestLineName { get; private set; }

    /// <summary>每条线路实测下载的样本大小（2MB）</summary>
    private const int SpeedSampleBytes = 2 * 1024 * 1024;

    /// <summary>
    /// 并行测速：对每条线路（直连 + 各 gh-proxy 镜像）实际下载 2MB 样本，按 MB/s 选最快的。
    /// 返回全部结果（Ms = 首字节延迟，MBps = 实测速度，0 = 失败）。
    /// </summary>
    public async Task<System.Collections.Generic.List<(string Name, string Prefix, int Ms, double MBps)>> DetectBestLineAsync()
    {
        string? assetUrl = null;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Vael-Updater");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = await http.GetStringAsync(
                $"https://api.github.com/repos/{GithubOwner}/{GithubRepo}/releases/latest");
            var rel = Newtonsoft.Json.Linq.JObject.Parse(json);
            foreach (var a in (Newtonsoft.Json.Linq.JArray?)rel["assets"] ?? new Newtonsoft.Json.Linq.JArray())
            {
                var an = (string?)a["name"] ?? "";
                if (an.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    an.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    assetUrl = (string?)a["browser_download_url"];
                    break;
                }
            }
        }
        catch (Exception ex) { LogService.Log($"测速：获取测试资源失败: {ex.Message}", "更新"); }

        // API 限流兜底：网页通道拿 tag → 拼最新安装包地址（CI 命名固定 Vael_Setup_<tag>.exe）
        if (assetUrl == null)
        {
            var tag = _webLatestTag ?? await GetLatestTagViaWebAsync();
            if (!string.IsNullOrEmpty(tag))
            {
                _webLatestTag = tag;
                assetUrl = $"https://github.com/{GithubOwner}/{GithubRepo}/releases/download/{tag}/Vael_Setup_{tag}.exe";
            }
        }

        // 测试地址：优先最新安装包（找不到则退回 releases 页面）
        var baseUrl = assetUrl ?? $"https://github.com/{GithubOwner}/{GithubRepo}/releases/latest";

        var tasks = LineCandidates.Select(async c =>
        {
            var sw = Stopwatch.StartNew();
            int ms = -1;
            long got = 0;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Vael-Updater");
                using var req = new HttpRequestMessage(HttpMethod.Get, c.Prefix + baseUrl);
                req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, SpeedSampleBytes - 1);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                if (!resp.IsSuccessStatusCode && (int)resp.StatusCode != 206) return (Name: c.Name, Prefix: c.Prefix, Ms: -1, MBps: 0d);
                ms = (int)sw.ElapsedMilliseconds;

                using var st = await resp.Content.ReadAsStreamAsync();
                var buf = new byte[65536];
                while (got < SpeedSampleBytes && sw.ElapsedMilliseconds < 20000)
                {
                    var n = await st.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, SpeedSampleBytes - got)));
                    if (n <= 0) break;
                    got += n;
                }
            }
            catch { }

            var sec = Math.Max(sw.Elapsed.TotalSeconds, 0.001);
            var mbps = got > 0 ? Math.Round(got / 1048576.0 / sec, 2) : 0d;
            return (Name: c.Name, Prefix: c.Prefix, Ms: got > 0 ? ms : -1, MBps: mbps);
        }).ToList();

        var arr = await Task.WhenAll(tasks);
        LastLineResults = arr.Select(t => (t.Name, t.Prefix, t.Ms, t.MBps)).ToList();

        var best = LastLineResults.Where(r => r.MBps > 0).OrderByDescending(r => r.MBps).FirstOrDefault();
        if (best.Name != null)
        {
            BestLineName = best.Name;
            LogService.Log($"线路测速完成：最快 {best.Name}（{best.MBps:F2} MB/s，首字节 {best.Ms} ms）；" +
                string.Join(" | ", LastLineResults.Select(r => $"{r.Name}:{(r.MBps > 0 ? $"{r.MBps:F2}MB/s" : "失败")}")), "更新");
        }
        else
        {
            BestLineName = null;
            LogService.Log("线路测速：全部线路均失败", "更新");
        }
        return LastLineResults;
    }

    /// <summary>更新下载前决定用哪个线路前缀：开启「自动检测最佳线路」时先实测下载速度，取最快</summary>
    private async Task<string> ResolveProxyPrefixAsync()
    {
        try
        {
            if (ConfigManager.Instance.UpdateProxyAuto)
            {
                var res = await DetectBestLineAsync();
                var best = res.Where(r => r.MBps > 0).OrderByDescending(r => r.MBps).FirstOrDefault();
                if (best.Name != null)
                {
                    LogService.Log($"自动选择最快线路: {best.Name}（{best.MBps:F2} MB/s）", "更新");
                    try { ConfigManager.Instance.UpdateProxy = best.Prefix; } catch { } // 同步手动线路下拉
                    return best.Prefix;
                }
                LogService.Log("自动线路测速全部失败，回退到当前设置的手动线路", "更新");
            }
        }
        catch (Exception ex) { LogService.Log($"自动选择线路异常: {ex.Message}", "更新"); }
        return ConfigManager.Instance.UpdateProxy ?? "";
    }

    /// <summary>
    /// 用测速选出的最快线路下载；若中途失败，按测速排名自动换下一条线路重试。
    /// </summary>
    private async Task DownloadWithFallbackAsync(string setupUrl, string destPath, string firstPrefix, CancellationToken token)
    {
        var order = new List<string> { firstPrefix };
        foreach (var r in LastLineResults.Where(r => r.MBps > 0).OrderByDescending(r => r.MBps))
            if (!order.Contains(r.Prefix)) order.Add(r.Prefix);
        foreach (var p in new[] { ConfigManager.Instance.UpdateProxy ?? "", "" })
            if (!order.Contains(p)) order.Add(p);

        Exception? last = null;
        foreach (var prefix in order.Take(4))
        {
            try
            {
                try { File.Delete(destPath); } catch { }
                if (prefix != firstPrefix)
                    LogService.Log($"换线路重试: {(string.IsNullOrEmpty(prefix) ? "直连" : prefix)}", "更新");
                await DownloadFileAsync(prefix + setupUrl, destPath, token);
                return;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                last = ex;
                LogService.Log($"线路下载失败 [{prefix}]: {ex.Message}", "更新");
            }
        }
        if (last != null) throw last;
    }

    /// <summary>安装器命令行：静默级别 + 就地覆盖当前程序目录（便携版关键）+ 安装日志</summary>
    private static string BuildSetupArgs(bool silentInstall)
    {
        var mode = silentInstall ? "/VERYSILENT" : "/SILENT";
        var dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var log = Path.Combine(ConfigManager.AppDataDir, "logs", "setup_update.log");
        try { Directory.CreateDirectory(Path.GetDirectoryName(log)!); } catch { }
        // 全后台：连同错误框一起抑制；可见进度模式：保留错误提示框，失败时用户能看到原因
        var suppress = silentInstall ? " /SUPPRESSMSGBOXES" : "";
        return $"{mode} /NORESTART{suppress} /DIR=\"{dir}\" /LOG=\"{log}\"";
    }

    /// <summary>
    /// 启动安装器后尽快退出本进程：安装器约 0.5~0.8s 后开始替换文件，
    /// 本进程必须在此之前释放 SBtools.dll / SBtools.exe 的占用（否则 MoveFile 报 in use）。
    /// 之前等 1.2s 再退 → 与安装器抢文件锁；配合 AppMutex 更会直接让静默安装取消。
    /// </summary>
    private static async Task ExitForInstallerAsync()
    {
        await Task.Delay(300);
        Environment.Exit(0);
    }

    /// <summary>上次更新尝试的目标版本（供下次启动判断更新是否被拦截/中断）</summary>
    public static string UpdateAttemptFile => Path.Combine(ConfigManager.AppDataDir, "update_attempt.txt");

    private static void WriteUpdateAttempt(string? targetVersion)
    {
        try
        {
            Directory.CreateDirectory(ConfigManager.AppDataDir);
            File.WriteAllText(UpdateAttemptFile, (targetVersion ?? "").Trim().TrimStart('v', 'V'));
        }
        catch { }
    }

    /// <summary>读取并清除更新尝试标记；返回上次想装到的版本号（没有则 null）</summary>
    public string? ConsumeUpdateAttempt()
    {
        try
        {
            if (!File.Exists(UpdateAttemptFile)) return null;
            var t = File.ReadAllText(UpdateAttemptFile).Trim();
            File.Delete(UpdateAttemptFile);
            return t;
        }
        catch { return null; }
    }

    /// <summary>更新器重启参数文件（安装器 [Code] 读取后拉起程序）</summary>
    public static string RelaunchArgsFile => Path.Combine(ConfigManager.AppDataDir, "relaunch_args.txt");

    /// <summary>
    /// 记录"更新完成后用什么参数重启"：
    ///   · 本次是开机自启（--autostart）→ 重启后仍按自启方式启动
    ///   · ★ 本次在后台（隐藏到托盘 / 静默启动未显示主窗口）→ 加 --background，重启后继续后台，不弹主窗口
    /// </summary>
    private static void WriteRelaunchArgs()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            bool autoStart = args.Any(a => a.Equals("--autostart", StringComparison.OrdinalIgnoreCase));
            bool background = false;
            try { background = SBtools.MainWindow.IsBackground; } catch { }

            var parts = new List<string>();
            if (autoStart) parts.Add("--autostart");
            if (background) parts.Add("--background");

            var relaunch = string.Join(" ", parts);
            Directory.CreateDirectory(ConfigManager.AppDataDir);
            File.WriteAllText(RelaunchArgsFile, relaunch);
            LogService.Log($"更新重启模式已记录: [{(string.IsNullOrEmpty(relaunch) ? "正常显示" : relaunch)}]" +
                           $"（后台={background}）", "更新");
        }
        catch { }
    }

    /// <summary>更新流程进行中（检查/下载/安装互斥，防自动检查与下载并发打架）</summary>
    public bool Busy { get; private set; }

    // ============================================================
    // ★ 强制测试更新：绕过 Updatum 的版本比较/资产过滤，直接拉最新 Release 的
    //   安装包下载并静默安装（本地已是最新版本时也能完整走一遍升级流程）
    // ============================================================
    public async Task<bool> ForceLatestSetupAsync()
    {
        if (Busy) { LogService.Log("更新流程进行中，跳过强制测试更新", "更新"); return false; }
        Busy = true;
        LastError = null;
        bool notified = false;
        void NotifyDone(bool ok)
        {
            if (notified) return;
            notified = true;
            try { DownloadCompleted?.Invoke(ok); } catch { }
        }
        try
        {
            try { DownloadStarted?.Invoke(); } catch { }
            LogService.Log("强制测试更新：直接获取最新 Release", "更新");

            string? tagName = null, dl = null, assetName = null;
            try
            {
                string json;
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("Vael-Updater");
                    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                    http.Timeout = TimeSpan.FromSeconds(30);
                    json = await http.GetStringAsync(
                        $"https://api.github.com/repos/{GithubOwner}/{GithubRepo}/releases/latest");
                }

                var rel = Newtonsoft.Json.Linq.JObject.Parse(json);
                tagName = (string?)rel["tag_name"] ?? "?";
                var assets = (Newtonsoft.Json.Linq.JArray?)rel["assets"];
                foreach (var a in assets ?? new Newtonsoft.Json.Linq.JArray())
                {
                    var an = (string?)a["name"] ?? "";
                    if (an.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        an.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                    {
                        dl = (string?)a["browser_download_url"];
                        assetName = an;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                LogService.Log($"强制测试更新：API 失败（{ex.Message}），改走网页通道", "更新");
            }

            // 鈽?API 限流兜底：网页通道 tag 鈫?按固定命名拼安装包地址
            if (dl == null)
            {
                var tag = _webLatestTag ?? await GetLatestTagViaWebAsync();
                if (!string.IsNullOrEmpty(tag))
                {
                    _webLatestTag = tag;
                    tagName = tag;
                    assetName = $"Vael_Setup_{tag}.exe";
                    dl = $"https://github.com/{GithubOwner}/{GithubRepo}/releases/download/{tag}/{assetName}";
                    LogService.Log($"强制测试更新：网页通道 {assetName}（{tag}）", "更新");
                }
            }
            if (dl == null)
            {
                LastError = $"无法获取最新 Release 的 Windows 安装包（{tagName ?? "无"}）";
                LogService.Log(LastError, "更新");
                NotifyDone(false);
                return false;
            }
            LogService.Log($"强制测试更新：{assetName}（{tagName}）", "更新");

            var setupPath = Path.Combine(ConfigManager.AppDataDir, "updates", assetName ?? "Vael_Setup.exe");
            try { Directory.CreateDirectory(Path.GetDirectoryName(setupPath)!); } catch { }
            try { File.Delete(setupPath); } catch { }
            var firstPrefix = await ResolveProxyPrefixAsync();
            await DownloadWithFallbackAsync(dl, setupPath, firstPrefix, CancellationToken.None);

            var len = 0L;
            try { len = new FileInfo(setupPath).Length; } catch { }
            if (len < 5 * 1024 * 1024)
            {
                LastError = $"安装包下载不完整（{len / 1024} KB），已中止";
                LogService.Log(LastError, "更新");
                try { File.Delete(setupPath); } catch { }
                NotifyDone(false);
                return false;
            }
            try { File.Delete(setupPath + ":Zone.Identifier"); } catch { }
            NotifyDone(true);

            WriteRelaunchArgs(); // 保留当前启动模式（开机静默 → 更新后仍静默）
            WriteUpdateAttempt(tagName);
            LogService.Log($"安装包就绪: {setupPath}，启动更新器（带进度条，装完自动重启）", "更新");
            var psi = new ProcessStartInfo(setupPath) { UseShellExecute = true };
            psi.Arguments = BuildSetupArgs(silentInstall: false);
            Process.Start(psi);
            await ExitForInstallerAsync();
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            LogService.Log($"强制测试更新失败: {ex.Message}", "更新");
            NotifyDone(false);
            return false;
        }
        finally { NotifyDone(false); Busy = false; }
    }

    // ============================================================
    // ★ 下载：Windows 直接拉安装包并静默升级（全后台可选）
    // ============================================================
    /// <param name="silentInstall">true=全后台（/VERYSILENT，无任何窗口）；false=显示安装进度条（/SILENT）</param>
    public async Task<bool> DownloadAsync(bool silentInstall = false)
    {
        if (Busy) return false;
        Busy = true;
        _downloadCts = new CancellationTokenSource();
        var token = _downloadCts.Token;
        LastError = null;

        try
        {
            try { DownloadStarted?.Invoke(); } catch { }
            LogService.Log("开始下载更新...", "更新");

            var release = _updater.LatestRelease;
            var assets = release?.Assets;

            // ★ API 限流兜底：拿不到 Release 资产时，用网页通道的最新 tag 拼安装包地址
            string? webSetupName = null, webSetupUrl = null;
            if (OperatingSystem.IsWindows() &&
                (assets == null || !assets.Any(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                                                    a.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase))))
            {
                var tag = _webLatestTag ?? await GetLatestTagViaWebAsync();
                if (!string.IsNullOrEmpty(tag))
                {
                    _webLatestTag = tag;
                    webSetupName = $"Vael_Setup_{tag}.exe";
                    webSetupUrl = $"https://github.com/{GithubOwner}/{GithubRepo}/releases/download/{tag}/{webSetupName}";
                    LogService.Log($"API 无 Release 资产，改用网页通道拼装安装包地址: {webSetupUrl}", "更新");
                }
            }

            if ((assets == null || assets.Count == 0) && webSetupUrl == null)
            {
                LastError = "Release 里没有资产（GitHub API 可能限流，网页通道也失败）";
                LogService.Log(LastError, "更新");
                DownloadCompleted?.Invoke(false);
                return false;
            }

            // ★ Windows 优先用安装包静默升级：
            //   不再"解压 dll 到 AppData + bat 换文件"（该模式易被启发式判为木马），
            //   改由 Inno 安装器正常替换文件。
            if (OperatingSystem.IsWindows())
            {
                var setup = assets?.FirstOrDefault(a =>
                    a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    a.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase));
                var setupUrl = setup?.BrowserDownloadUrl ?? webSetupUrl;
                var setupName = setup?.Name ?? webSetupName;
                if (setupUrl != null)
                {
                    LogService.Log($"已选择安装包资产: {setupName}", "更新");
                    var setupPath = Path.Combine(ConfigManager.AppDataDir, "updates", setupName ?? "Vael_Setup.exe");
                    try { Directory.CreateDirectory(Path.GetDirectoryName(setupPath)!); } catch { }
                    try { File.Delete(setupPath); } catch { }

                    var linePrefix = await ResolveProxyPrefixAsync();
                    await DownloadWithFallbackAsync(setupUrl, setupPath, linePrefix, token);

                    // ★ 完整性校验：远端返回 HTML/0 字节时绝不能当安装包执行
                    var len = 0L;
                    try { len = new FileInfo(setupPath).Length; } catch { }
                    if (len < 5 * 1024 * 1024)
                    {
                        LastError = $"安装包下载不完整（{len / 1024} KB），已中止";
                        LogService.Log(LastError, "更新");
                        try { File.Delete(setupPath); } catch { }
                        DownloadCompleted?.Invoke(false);
                        return false;
                    }
                    // 去掉 MOTW 标记，避免"来自 Internet 的文件"二次拦截
                    try { File.Delete(setupPath + ":Zone.Identifier"); } catch { }
                    LogService.Log($"安装包下载完成: {setupPath}（{len / 1024 / 1024} MB）", "更新");

                    // ★ 记录重启模式：开机静默启动的实例，更新重启后仍保持静默（不弹主窗口）
                    WriteRelaunchArgs();
                    WriteUpdateAttempt(LatestVersion);

                    try { DownloadCompleted?.Invoke(true); } catch { }
                    // silentInstall=true：/VERYSILENT 全后台无窗口；否则 /SILENT 显示进度条
                    // ★ /DIR=当前程序目录：便携版（如 K:\Vael）更新时就地覆盖，
                    //   否则 Inno 会默认装到 %LocalAppData%\Programs\Vael 变成两份
                    var psi = new ProcessStartInfo(setupPath) { UseShellExecute = true };
                    psi.Arguments = BuildSetupArgs(silentInstall);
                    LogService.Log($"启动安装器（{psi.Arguments}）", "更新");
                    Process.Start(psi);
                    await ExitForInstallerAsync();
                    return true;
                }
                // ★ Windows 不再回退 ZIP 更新：解压 dll 到 AppData 正是误报根源
                LastError = "Release 缺少 Windows 安装包（Vael_Setup），请到发布页手动下载";
                LogService.Log(LastError, "更新");
                DownloadCompleted?.Invoke(false);
                return false;
            }

            // ★ 非 Windows：不做"解压 ZIP + 替换 DLL"（旧方案既误报又不可靠），
            //   直接提示到发布页手动下载。整段 ZIP/pending_update 死代码已删除。
            LastError = $"当前平台（{CurrentRuntimeId()}）不支持自动升级，请到 GitHub Releases 手动下载";
            LogService.Log(LastError, "更新");
            DownloadCompleted?.Invoke(false);
            return false;
        }
        catch (OperationCanceledException)
        {
            LastError = "用户取消了下载";
            LogService.Log(LastError, "更新");
            DownloadCancelled?.Invoke();
            DownloadCompleted?.Invoke(false);
            return false;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            LogService.Log($"下载失败: {ex.Message}", "更新");
            DownloadCompleted?.Invoke(false);
            return false;
        }
        finally
        {
            Busy = false; // 失败/取消后允许重试（安装包成功路径随 Exit 退出，复位无影响）
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    // ============================================================
    // ★ 安装：Windows 由安装包接管（DownloadAsync 里已启动并退出）；
    //   其余平台不支持自动替换，明确报错。旧版"bat + xcopy + taskkill"
    //   替换脚本已整体删除（死代码，且是杀软启发式误报的字符串特征）。
    // ============================================================
    public Task<bool> InstallAsync(IProgress<double>? progress = null)
    {
        try
        {
            progress?.Report(0.1);
            if (HasPendingUpdate)
            {
                LastError = "更新包已就绪，但当前平台不支持自动替换，请手动安装";
                LogService.Log(LastError, "更新");
            }
            else
            {
                LastError = OperatingSystem.IsWindows()
                    ? "Windows 更新由安装包直接完成，无需二次安装"
                    : "没有可安装的更新";
                LogService.Log(LastError, "更新");
            }
            InstallCompleted?.Invoke(false);
            return Task.FromResult(false);
        }
        catch (Exception ex)
        {
            LogService.Log($"安装失败: {ex.Message}", "更新");
            InstallCompleted?.Invoke(false);
            return Task.FromResult(false);
        }
    }

    /// <summary>下载后立即安装（一步到位）。</summary>
    public async Task<bool> DownloadAndInstallAsync()
    {
        if (!await DownloadAsync()) return false;
        return await InstallAsync();
    }

    public void CancelDownload()
    {
        try
        {
            _downloadCts?.Cancel();
            LogService.Log("已请求取消下载", "更新");
        }
        catch { }
    }

    public string GetChangelog()
    {
        try
        {
            var c = _updater.GetChangelog();
            if (!string.IsNullOrWhiteSpace(c)) return c;
        }
        catch { }
        // API 限流兜底：用网页通道（Atom）拿到的本版更新说明
        if (!string.IsNullOrWhiteSpace(_webChangelog)) return _webChangelog;
        return "暂无更新说明";
    }

    public void StartAutoCheck(TimeSpan? interval = null)
    {
        try
        {
            var span = interval ?? TimeSpan.FromHours(1);
            StopAutoCheck();

            _autoCheckTimer = new System.Timers.Timer(span.TotalMilliseconds) { AutoReset = true };
            _autoCheckTimer.Elapsed += async (_, _) =>
            {
                try
                {
                    var hasUpdate = await CheckForUpdatesAsync();
                    AutoCheckCompleted?.Invoke(hasUpdate);
                }
                catch (Exception ex)
                {
                    LogService.Log($"定时检查异常: {ex.Message}", "更新");
                }
            };
            _autoCheckTimer.Start();

            LogService.Log($"定时自动检查已启动，间隔 {span}", "更新");
        }
        catch (Exception ex)
        {
            LogService.Log($"启动定时检查失败: {ex.Message}", "更新");
        }
    }

    public void StopAutoCheck()
    {
        try
        {
            _autoCheckTimer?.Stop();
            _autoCheckTimer?.Dispose();
            _autoCheckTimer = null;
        }
        catch { }
    }

    // ============================================================
    // 下载文件（带进度 + 速度）
    // ============================================================
    private async Task DownloadFileAsync(string url, string destPath, CancellationToken token)
    {
        using var http = new HttpClient();
        http.Timeout = TimeSpan.FromMinutes(30);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Vael/1.0");

        using var response = await http.GetAsync(
            url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? 0;

        using var stream = await response.Content.ReadAsStreamAsync(token);
        using var fileStream = File.Create(destPath);

        var buffer = new byte[81920];
        long totalRead = 0;
        var lastReport = DateTime.Now;
        long lastBytes = 0;
        int lastPercent = -1;

        while (true)
        {
            token.ThrowIfCancellationRequested();

            var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), token);
            if (read == 0) break;

            await fileStream.WriteAsync(buffer.AsMemory(0, read), token);
            totalRead += read;

            var now = DateTime.Now;
            var elapsed = (now - lastReport).TotalSeconds;
            if (elapsed >= 0.3)
            {
                if (totalBytes > 0)
                {
                    var percent = (int)(totalRead * 100 / totalBytes);
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        DownloadProgressChanged?.Invoke(percent);
                    }
                }

                var bytesPerSec = (totalRead - lastBytes) / elapsed;
                DownloadSpeedChanged?.Invoke(FormatSpeed(bytesPerSec));

                lastReport = now;
                lastBytes = totalRead;
            }
        }

        DownloadProgressChanged?.Invoke(100);
        DownloadSpeedChanged?.Invoke("完成");
    }

    private static string FormatSpeed(double bps)
    {
        if (bps <= 0) return "0 MB/s";
        const double KB = 1024;
        const double MB = 1024 * 1024;
        if (bps >= MB) return $"{bps / MB:F2} MB/s";
        if (bps >= KB) return $"{bps / KB:F0} KB/s";
        return $"{bps:F0} B/s";
    }
}