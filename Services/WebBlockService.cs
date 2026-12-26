using Avalonia.Threading;
using Microsoft.Win32;
using SBtools.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SBtools.Services;

/// <summary>
/// 「限制所有浏览器访问网页」：
///   1) 用 Windows 防火墙按程序路径拦截所有已知浏览器的出站连接（只拦浏览器进程，微信等其它程序不受影响）；
///   2) 轮询发现浏览器窗口后弹出拦截提示页（WebBlockWindow，左 33% 图 + 右侧英文标题/中文小字 + 标题图）。
/// 防火墙规则需要管理员权限；开启状态持久化在 ConfigManager.BrowserBlockEnabled。
/// </summary>
public static class WebBlockService
{
    private const string RulePrefix = "Vael-WebBlock-";
    private const string LogTag = "网页限制";

    // 已知浏览器进程名（含国产浏览器）
    private static readonly string[] BrowserExeNames =
    {
        "msedge.exe", "chrome.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe",
        "360se.exe", "360chrome.exe", "QQBrowser.exe", "sogouexplorer.exe", "uc.exe",
        "2345explorer.exe", "maxthon.exe", "iexplore.exe", "quark.exe", "liebao.exe", "theworld.exe",
    };

    private static System.Timers.Timer? _timer;
    private static Views.WebBlockWindow? _window;
    private static readonly object _sync = new();
    private static readonly HashSet<int> _dismissed = new();
    private static volatile bool _enforcing;

    public static bool IsEnforcing => _enforcing;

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

    private static bool IsBrowserName(string exeName)
        => BrowserExeNames.Any(n => n.Equals(exeName, StringComparison.OrdinalIgnoreCase));

    /// <summary>收集本机浏览器 exe 的完整路径（运行中进程 + 注册表 App Paths + 常见安装位置）</summary>
    public static List<string> FindBrowserExes()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!OperatingSystem.IsWindows()) return set.ToList();

        // 1) 运行中的浏览器进程（能拿到完整路径）
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (!IsBrowserName(p.ProcessName + ".exe")) continue;
                    var path = p.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) set.Add(path);
                }
                catch { }
            }
        }
        catch { }

        // 2) 注册表 App Paths（HKLM + HKCU）
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var exe in BrowserExeNames)
            {
                try
                {
                    using var k = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
                    var raw = k?.GetValue(null) as string;
                    if (string.IsNullOrEmpty(raw)) continue;
                    var path = raw.Trim().Trim('"');
                    if (File.Exists(path)) set.Add(path);
                }
                catch { }
            }
        }

        // 3) 常见安装位置
        try
        {
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var known = new List<string>
            {
                Path.Combine(pf86, "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(pf, "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(lad, "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(pf86, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(lad, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(pf, "Mozilla Firefox", "firefox.exe"),
                Path.Combine(pf86, "Mozilla Firefox", "firefox.exe"),
                Path.Combine(pf, "BraveSoftware", "Brave-Browser", "Application", "brave.exe"),
                Path.Combine(pf86, "360", "360se", "360se.exe"),
                Path.Combine(pf86, "360", "360Chrome", "Chrome", "Application", "360chrome.exe"),
                Path.Combine(pf, "Tencent", "QQBrowser", "QQBrowser.exe"),
                Path.Combine(pf86, "Tencent", "QQBrowser", "QQBrowser.exe"),
                Path.Combine(pf86, "SogouExplorer", "SogouExplorer.exe"),
                Path.Combine(pf, "Opera", "opera.exe"),
                Path.Combine(lad, "Programs", "Opera", "opera.exe"),
                Path.Combine(pf, "Vivaldi", "Application", "vivaldi.exe"),
            };
            foreach (var p in known)
                if (File.Exists(p)) set.Add(p);
        }
        catch { }

        return set.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static Task<(int code, string output)> RunNetshAsync(string args)
    {
        return Task.Run(() =>
        {
            try
            {
                var psi = new ProcessStartInfo("netsh", "advfirewall firewall " + args)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using var p = Process.Start(psi);
                if (p == null) return (-1, "无法启动 netsh");
                var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } }
                return (p.HasExited ? p.ExitCode : -1, output.Trim());
            }
            catch (Exception ex) { return (-1, ex.Message); }
        });
    }

    private static string RuleName(string exePath) => RulePrefix + Path.GetFileNameWithoutExtension(exePath);

    private static async Task RemoveAllRulesAsync()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var exe in FindBrowserExes()) names.Add(RuleName(exe));
        foreach (var exe in BrowserExeNames) names.Add(RulePrefix + Path.GetFileNameWithoutExtension(exe));
        foreach (var n in names)
            await RunNetshAsync($"delete rule name=\"{n}\"");
    }

    /// <summary>开启：添加浏览器出站拦截规则并开始监视浏览器窗口</summary>
    public static async Task<(bool ok, string message)> EnableAsync()
    {
        if (!OperatingSystem.IsWindows()) return (false, "仅支持 Windows");
        if (!IsAdmin()) return (false, "需要管理员权限：请以管理员身份运行 Vael 后再开启");

        var exes = FindBrowserExes();
        if (exes.Count == 0) return (false, "未找到已安装的浏览器");

        await RemoveAllRulesAsync();

        int okCount = 0;
        foreach (var exe in exes)
        {
            var name = RuleName(exe);
            var (code, output) = await RunNetshAsync(
                $"add rule name=\"{name}\" dir=out action=block program=\"{exe}\" enable=yes profile=any");
            if (code == 0) okCount++;
            else LogService.Log($"添加防火墙规则失败 [{exe}]: {code} {output}", LogTag);
        }

        if (okCount == 0) return (false, "防火墙规则添加失败（请以管理员身份运行 Vael）");

        LogService.Log($"网页限制已开启：已拦截 {okCount} 个浏览器（{string.Join(", ", exes.Select(Path.GetFileName))}）", LogTag);
        StartMonitor();
        return (true, $"已开启：已拦截 {okCount} 个浏览器，微信等其它程序不受影响");
    }

    /// <summary>关闭：移除浏览器拦截规则并停止监视（移除规则同样需要管理员权限）</summary>
    public static async Task<(bool ok, string message)> DisableAsync()
    {
        if (!IsAdmin()) return (false, "需要管理员权限：请以管理员身份运行 Vael 后再关闭");
        StopMonitor();
        await RemoveAllRulesAsync();
        LogService.Log("网页限制已关闭：已移除浏览器拦截规则", LogTag);
        return (true, "已关闭：浏览器恢复正常访问");
    }

    /// <summary>程序启动时：若配置为开启，则重新开始监视（防火墙规则本身会持久保留）</summary>
    public static void StartIfEnabled()
    {
        try
        {
            if (ConfigManager.Instance.BrowserBlockEnabled) StartMonitor();
        }
        catch { }
    }

    /// <summary>预览拦截页（不开启限制）</summary>
    public static void Preview()
    {
        try
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_window != null) { _window.Activate(); return; }
                _window = new Views.WebBlockWindow();
                _window.Closed += (_, _) => _window = null;
                _window.Show();
            });
        }
        catch { }
    }

    // ============================================================
    // 监视浏览器窗口 → 弹出拦截页
    // ============================================================
    private static void StartMonitor()
    {
        if (_timer == null)
        {
            _timer = new System.Timers.Timer(800) { AutoReset = true };
            _timer.Elapsed += (_, _) => CheckBrowsers();
        }
        _enforcing = true;
        _timer.Start();
        CheckBrowsers();
    }

    private static void StopMonitor()
    {
        try { _timer?.Stop(); } catch { }
        _enforcing = false;
        lock (_sync) _dismissed.Clear();
        Dispatcher.UIThread.Post(CloseWindow);
    }

    private static void CheckBrowsers()
    {
        if (!_enforcing) return;
        try
        {
            var running = new List<int>();
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (!IsBrowserName(p.ProcessName + ".exe")) continue;
                    if (p.MainWindowHandle == IntPtr.Zero) continue;
                    running.Add(p.Id);
                }
                catch { }
            }

            if (running.Count == 0)
            {
                lock (_sync) _dismissed.Clear();
                Dispatcher.UIThread.Post(CloseWindow);
                return;
            }

            bool needShow;
            lock (_sync) needShow = running.Any(id => !_dismissed.Contains(id));
            if (needShow) Dispatcher.UIThread.Post(ShowWindow);
        }
        catch { }
    }

    private static void ShowWindow()
    {
        try
        {
            if (!_enforcing) return;
            if (_window != null) return;
            _window = new Views.WebBlockWindow();
            _window.Closed += (_, _) =>
            {
                _window = null;
                MarkCurrentBrowsersDismissed();
            };
            _window.Show();
        }
        catch (Exception ex)
        {
            LogService.Log($"显示拦截页失败: {ex.Message}", LogTag);
        }
    }

    private static void CloseWindow()
    {
        try
        {
            var w = _window;
            _window = null;
            w?.Close();
        }
        catch { }
    }

    private static void MarkCurrentBrowsersDismissed()
    {
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (IsBrowserName(p.ProcessName + ".exe") && p.MainWindowHandle != IntPtr.Zero)
                        lock (_sync) _dismissed.Add(p.Id);
                }
                catch { }
            }
        }
        catch { }
    }
}
