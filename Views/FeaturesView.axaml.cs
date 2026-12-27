using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SBtools.Services;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SBtools.Views;

public partial class FeaturesView : UserControl
{
    private string? _mountedDriveLetter;
    private int _dailyQuoteIndex = -1;

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        LoadRandomImage();
        _ = LoadHomeChangelogAsync();
    }

    // ============================================================
    // 本次更新卡片：跟随 GitHub Releases 最新版（离线保持内置文案）
    // ============================================================
    private static bool _changelogFetched;

    private async Task LoadHomeChangelogAsync()
    {
        if (_changelogFetched) return;
        _changelogFetched = true;
        try
        {
            var releases = await UpdateService.Instance.GetOnlineChangelogAsync(1);
            if (releases.Count == 0) return;
            var (tag, body) = releases[0];
            UpdateCardTitle.Text = $"本次更新 v{tag}";
            if (!string.IsNullOrWhiteSpace(body))
                UpdateCardBody.Text = body;
        }
        catch { /* 离线：保持 XAML 内置文案 */ }
    }

    // ============================================================
    // 梗图合集（功能页卡片入口 + 主页随机一图）
    // ============================================================
    private void GalleryTile_Click(object? sender, RoutedEventArgs e) => MainWindow.ShowGallery();

    private void WidgetTile_Click(object? sender, RoutedEventArgs e)
        => MainWindow.ShowWidgetPage();

    private void LoadRandomImage()
    {
        try
        {
            if (!GalleryService.HasCache || RandomImage.Source != null) return;

            var dir = GalleryService.CacheDir;
            var files = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);
            var imgs = Array.FindAll(files, f =>
                f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase));
            if (imgs.Length == 0) return;

            var pick = imgs[Random.Shared.Next(imgs.Length)];
            RandomImage.Source = new Avalonia.Media.Imaging.Bitmap(pick);
        }
        catch (Exception ex)
        {
            LogService.Log($"主页随机图加载失败: {ex.Message}", "功能");
        }
    }

    private static readonly string[] _dailyQuotes =
    {
        "行到水穷处，坐看云起时。",
        "日拱一卒，功不唐捐。",
        "路虽远，行则将至；事虽难，做则必成。",
        "不积跬步，无以至千里。",
        "凡是过往，皆为序章。",
        "山不让尘，川不辞盈。",
        "追风赶月莫停留，平芜尽处是春山。",
        "心之所向，素履以往。",
        "星光不负赶路人。",
        "保持热爱，奔赴山海。",
        "博观而约取，厚积而薄发。",
        "长风破浪会有时，直挂云帆济沧海。",
        "人生如逆旅，我亦是行人。",
        "努力尽今夕，少年犹可夸。",
        "道阻且长，行则将至。",
    };

    public FeaturesView()
    {
        InitializeComponent();
        LoadDailyQuote();
        try
        {
            var v = typeof(FeaturesView).Assembly.GetName().Version;
            if (v != null) HeaderVersionText.Text = $"v{v.Major}.{v.Minor}.{v.Build}";
        }
        catch { }
    }

    private void LoadDailyQuote()
    {
        try
        {
            if (_dailyQuoteIndex < 0)
                _dailyQuoteIndex = DateTime.Now.DayOfYear % _dailyQuotes.Length;
            DailyQuoteText.Text = _dailyQuotes[_dailyQuoteIndex];
        }
        catch { }
    }

    private void DailyQuoteCard_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            _dailyQuoteIndex = (_dailyQuoteIndex + 1) % _dailyQuotes.Length;
            DailyQuoteText.Text = _dailyQuotes[_dailyQuoteIndex];
        }
        catch { }
    }

    private void PlayCctvButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            MainWindow.PlayCctv();
        }
        catch (Exception ex)
        {
            LogService.Log($"播放 CCTV 异常: {ex.Message}", "播放");
        }
    }

    private void NetworkTile_Click(object? sender, RoutedEventArgs e)
        => MainWindow.NavigateTo("network");

    // ============================================================
    // Windows 11 绕过配置要求升级 —— 步骤式状态机
    //   Idle →(选 ISO)→ Busy[挂载] → Mounted →(启动)→ Busy[启动] → Launched →(卸载)→ Idle
    //   进入页面时从系统实际状态（已挂载 ISO / setup 进程）恢复，而不是只信上次内存状态
    // ============================================================
    private enum Win11Phase { Idle, Busy, Mounted, Launched }

    private Win11Phase _win11Phase = Win11Phase.Idle;
    private int _win11BusyStep;          // Busy 时高亮的步骤：1=挂载 2=启动 3=卸载
    private string? _win11IsoPath;
    private string? _win11DriveLetter;
    private string? _win11Error;         // 追加在状态详情后
    private string? _win11IdleDetail;    // Idle 时的自定义说明（如“已卸载 ISO”）

    private async void Win11Tile_Click(object? sender, RoutedEventArgs e)
    {
        HomeView.IsVisible = false;
        Win11Detail.IsVisible = true;
        await RefreshWin11StateAsync();
    }

    private void BackButton_Click(object? sender, RoutedEventArgs e)
    {
        Win11Detail.IsVisible = false;
        HomeView.IsVisible = true;
    }

    /// <summary>进入页面时：从系统实际状态恢复（已挂载 ISO？setup 进程在？）</summary>
    private async Task RefreshWin11StateAsync()
    {
        if (_win11Phase == Win11Phase.Busy) { ApplyWin11Ui(); return; }

        // 先清掉上次的错误提示，避免旧文案滞留
        _win11Error = null;
        _win11IdleDetail = null;
        ApplyWin11Ui();

        try
        {
            if (OperatingSystem.IsWindows())
            {
                // 注意：Get-DiskImage 不带 -ImagePath 是「缺少必填参数」（旧代码一直没用对）→ 改用 CIM MSFT_DiskImage
                const string script = @"
$ErrorActionPreference = 'SilentlyContinue'
$imgs = @()
try {
    $imgs = Get-CimInstance -Namespace root/Microsoft/Windows/Storage -ClassName MSFT_DiskImage |
            Where-Object { $_.Attached -and $_.ImagePath -like '*.iso' }
} catch {}
foreach ($img in $imgs) {
    $dl = ''
    try {
        $part = Get-Partition -DiskNumber $img.DiskNumber -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($part -and $part.DriveLetter) { $dl = [string]$part.DriveLetter }
    } catch {}
    Write-Output ('ISO|' + $img.ImagePath + '|' + $dl)
}
$p = Get-Process -Name setup,setupPrep,SetupHost -ErrorAction SilentlyContinue | Select-Object -First 1
if ($p) { Write-Output ('SETUP|' + $p.ProcessName) }
exit 0
";
                var (code, output, _) = await RunPowerShellAsync(script);
                if (code == 0)
                {
                    string? iso = null, drive = null;
                    bool setupRunning = false;
                    foreach (var raw in (output ?? "").Split('\n'))
                    {
                        var line = raw.Trim();
                        if (line.StartsWith("ISO|"))
                        {
                            var parts = line.Split('|');
                            if (parts.Length >= 2 && string.IsNullOrEmpty(iso))
                            {
                                iso = parts[1];
                                if (parts.Length >= 3) drive = parts[2].Trim();
                            }
                        }
                        else if (line.StartsWith("SETUP|")) setupRunning = true;
                    }

                    // CIM 拿不到时兜底：CD-ROM 光驱里有 setup.exe 也算已挂载（拿不到 ISO 路径）
                    if (string.IsNullOrEmpty(iso))
                    {
                        var cd = FindMountedIsoDrive();
                        if (!string.IsNullOrEmpty(cd)) { iso = "__cdrom__"; drive = cd; }
                    }

                    if (!string.IsNullOrEmpty(iso))
                    {
                        _win11IsoPath = iso == "__cdrom__" ? null : iso;
                        _win11DriveLetter = string.IsNullOrEmpty(drive) ? FindMountedIsoDrive() : drive;
                        _win11Phase = setupRunning ? Win11Phase.Launched : Win11Phase.Mounted;
                    }
                    else if (_win11Phase is Win11Phase.Mounted or Win11Phase.Launched)
                    {
                        // 之前挂载的 ISO 已经不在了 → 回到未开始
                        _win11Phase = Win11Phase.Idle;
                        _win11IsoPath = null;
                        _win11DriveLetter = null;
                    }
                }
            }
        }
        catch { }
        ApplyWin11Ui();
    }

    /// <summary>兜底：从 CD-ROM 光驱里找带 setup.exe 的盘符（有些 ISO 挂载后 Get-Volume 拿不到盘符）</summary>
    private static string? FindMountedIsoDrive()
    {
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.CDRom || !d.IsReady) continue;
                if (File.Exists(Path.Combine(d.RootDirectory.FullName, "setup.exe")))
                    return d.Name.TrimEnd('\\', ':');
            }
        }
        catch { }
        return null;
    }

    /// <summary>按状态刷新整个详情页：步骤条 / 状态文案 / 按钮组 / 管理员提示</summary>
    private void ApplyWin11Ui()
    {
        if (Win11Detail == null) return;

        bool en = LocalizationService.IsEnglish;
        bool busy = _win11Phase == Win11Phase.Busy;
        bool attached = _win11Phase is Win11Phase.Mounted or Win11Phase.Launched;

        bool admin;
        try { admin = OperatingSystem.IsWindows() && IsAdministratorWindows(); } catch { admin = false; }

        // ---- 步骤条 ----
        int cur = _win11Phase switch
        {
            Win11Phase.Busy => _win11BusyStep,
            Win11Phase.Mounted => 2,
            Win11Phase.Launched => 3,
            _ => 0,
        };
        var dots = new[] { Win11StepDot1, Win11StepDot2, Win11StepDot3, Win11StepDot4 };
        var nums = new[] { Win11StepNum1, Win11StepNum2, Win11StepNum3, Win11StepNum4 };
        var steps = new[] { Win11Step1, Win11Step2, Win11Step3, Win11Step4 };
        for (int i = 0; i < 4; i++)
        {
            bool done = i < cur;
            dots[i].Background = new SolidColorBrush(Color.Parse(done ? "#2E8B57" : i == cur ? "#0078D4" : "#33808080"));
            nums[i].Text = done ? "✓" : (i + 1).ToString();
            steps[i].Opacity = (done || i == cur) ? 1 : 0.42;
        }

        // ---- 状态文案 ----
        string title, detail;
        switch (_win11Phase)
        {
            case Win11Phase.Busy:
                title = _win11BusyStep switch
                {
                    1 => en ? "Mounting ISO…" : "正在挂载 ISO…",
                    2 => en ? "Starting Setup…" : "正在启动安装程序…",
                    _ => en ? "Unmounting ISO…" : "正在卸载 ISO…",
                };
                detail = _win11IsoPath ?? "";
                break;
            case Win11Phase.Mounted:
                title = en ? "ISO mounted — ready to start Setup" : "ISO 已挂载 — 可以启动安装程序了";
                detail = BuildWin11MountedDetail(en, launched: false);
                break;
            case Win11Phase.Launched:
                title = en ? "Windows 11 Setup launched (/product server)" : "安装程序已启动（/product server 模式）";
                detail = BuildWin11MountedDetail(en, launched: true);
                break;
            default:
                title = en ? "No ISO selected yet" : "尚未选择 ISO";
                detail = _win11IdleDetail ?? (en
                    ? "Pick a Windows 11 installation image (.iso) — Vael mounts it and starts Setup automatically."
                    : "选择一个 Windows 11 安装镜像（.iso），程序会自动挂载并启动安装程序。");
                break;
        }
        if (!string.IsNullOrEmpty(_win11Error))
            detail = (detail.Length > 0 ? detail + "\n" : "") + _win11Error;

        Win11StatusTitle.Text = title;
        Win11StatusText.Text = detail;

        // ---- 按钮组（按状态显隐） ----
        Win11SelectIsoButton.IsVisible = _win11Phase == Win11Phase.Idle;
        Win11SelectIsoButton.IsEnabled = !busy;

        Win11StartSetupButton.IsVisible = attached;
        Win11StartSetupButton.IsEnabled = !busy;
        Win11StartSetupButton.Content = _win11Phase == Win11Phase.Launched
            ? (en ? "Restart Setup" : "重新启动安装程序")
            : (en ? "Start Windows 11 Setup" : "启动 Windows 11 安装程序");

        Win11PickOtherButton.IsVisible = attached;
        Win11PickOtherButton.IsEnabled = !busy;

        Win11UnmountButton.IsVisible = attached;
        Win11UnmountButton.IsEnabled = !busy;

        // ---- 管理员提示：管理员运行时不显示 ----
        Win11AdminNotice.IsVisible = !admin;
    }

    private string BuildWin11MountedDetail(bool en, bool launched)
    {
        var file = string.IsNullOrEmpty(_win11IsoPath) ? "?" : Path.GetFileName(_win11IsoPath);
        var drive = string.IsNullOrEmpty(_win11DriveLetter) ? "?" : _win11DriveLetter;
        var s = $"{file}  →  {drive}:";
        return s + (launched
            ? (en ? "\nSetup is running — follow its prompts. When the upgrade is done, come back and click “Unmount ISO”."
                  : "\n安装程序已启动，请按它的提示完成升级；装完后回到这里点「卸载 ISO」。")
            : (en ? "\nClick “Start Windows 11 Setup” to run setup.exe /product server."
                  : "\n点击「启动 Windows 11 安装程序」以 /product server 模式运行 setup.exe。"));
    }

    // ============================================================
    // 按钮：选 ISO（含换 ISO）/ 启动安装程序 / 卸载 ISO
    // ============================================================
    private async void Win11SelectIsoButton_Click(object? sender, RoutedEventArgs e) => await PickWin11IsoAsync();
    private async void Win11PickOtherButton_Click(object? sender, RoutedEventArgs e) => await PickWin11IsoAsync();
    private async void Win11StartSetupButton_Click(object? sender, RoutedEventArgs e) => await StartWin11SetupAsync();
    private async void Win11UnmountButton_Click(object? sender, RoutedEventArgs e) => await UnmountWin11Async();

    /// <summary>选 ISO → 挂载 → 自动启动安装程序（如果之前挂着别的 ISO，会先卸掉）</summary>
    private async Task PickWin11IsoAsync()
    {
        if (_win11Phase == Win11Phase.Busy) return;
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                _win11Error = "❌ 此功能仅支持 Windows";
                ApplyWin11Ui();
                return;
            }
            if (!IsAdministratorWindows())
            {
                _win11Error = "❌ 需要管理员权限。请右键程序 → 「以管理员身份运行」";
                ApplyWin11Ui();
                MainWindow.PushToast("权限不足", "此功能需要管理员权限");
                return;
            }

            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null)
            {
                _win11Error = "❌ 无法获取窗口句柄";
                ApplyWin11Ui();
                return;
            }

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择 Windows 11 ISO 文件",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("ISO 镜像") { Patterns = new[] { "*.iso" } },
                    new FilePickerFileType("所有文件") { Patterns = new[] { "*.*" } }
                }
            });

            if (files == null || files.Count == 0) return; // 取消：保持原状态

            var isoPath = files[0].Path.LocalPath;
            if (!File.Exists(isoPath))
            {
                _win11Error = $"❌ 文件不存在: {isoPath}";
                ApplyWin11Ui();
                return;
            }

            _win11Error = null;

            // 已挂着别的 ISO → 先卸载，避免残留多个光驱
            if (_win11Phase is Win11Phase.Mounted or Win11Phase.Launched && !string.IsNullOrEmpty(_win11IsoPath))
                await UnmountKnownIsoAsync();

            _win11IsoPath = isoPath;
            _win11DriveLetter = null;
            _win11Phase = Win11Phase.Busy;
            _win11BusyStep = 1;
            ApplyWin11Ui();
            LogService.Log($"挂载 ISO: {isoPath}", "Win11升级");

            var drive = await MountIsoAsync(isoPath);
            if (string.IsNullOrEmpty(drive))
            {
                _win11Phase = Win11Phase.Idle;
                _win11IsoPath = null;
                _win11Error = "❌ 挂载失败，请检查文件是否为有效 ISO";
                ApplyWin11Ui();
                return;
            }

            _win11DriveLetter = drive;
            _win11Phase = Win11Phase.Mounted;
            ApplyWin11Ui();

            await StartWin11SetupAsync();
        }
        catch (Exception ex)
        {
            if (_win11Phase == Win11Phase.Busy)
                _win11Phase = string.IsNullOrEmpty(_win11DriveLetter) ? Win11Phase.Idle : Win11Phase.Mounted;
            _win11Error = $"❌ 异常: {ex.Message}";
            ApplyWin11Ui();
            LogService.Log($"Win11 升级异常: {ex.Message}", "Win11升级");
        }
    }

    private async Task StartWin11SetupAsync()
    {
        if (_win11Phase is not (Win11Phase.Mounted or Win11Phase.Launched)) return;
        try
        {
            if (!OperatingSystem.IsWindows()) return;

            if (string.IsNullOrEmpty(_win11DriveLetter)) _win11DriveLetter = FindMountedIsoDrive();
            if (string.IsNullOrEmpty(_win11DriveLetter))
            {
                _win11Error = "❌ 找不到挂载的盘符，请重新选择 ISO";
                ApplyWin11Ui();
                return;
            }
            if (!IsAdministratorWindows())
            {
                _win11Error = "❌ 需要管理员权限。请右键程序 → 「以管理员身份运行」";
                ApplyWin11Ui();
                return;
            }

            _win11Error = null;
            _win11Phase = Win11Phase.Busy;
            _win11BusyStep = 2;
            ApplyWin11Ui();

            var ok = await RunSetupAsync(_win11DriveLetter);
            if (ok)
            {
                _win11Phase = Win11Phase.Launched;
                MainWindow.PushToast("安装程序已启动", "请按屏幕提示完成升级");
            }
            else
            {
                _win11Phase = Win11Phase.Mounted;
                _win11Error = "⚠️ 未能启动 setup.exe，请手动打开挂载的盘符运行 setup.exe";
            }
            ApplyWin11Ui();
        }
        catch (Exception ex)
        {
            _win11Phase = Win11Phase.Mounted;
            _win11Error = $"❌ 启动失败: {ex.Message}";
            ApplyWin11Ui();
        }
    }

    private async Task UnmountWin11Async()
    {
        if (_win11Phase == Win11Phase.Busy) return;
        try
        {
            if (!OperatingSystem.IsWindows()) return;

            _win11Error = null;
            _win11Phase = Win11Phase.Busy;
            _win11BusyStep = 3;
            ApplyWin11Ui();

            var ok = await UnmountKnownIsoAsync();
            _win11IsoPath = null;
            _win11DriveLetter = null;
            _win11Phase = Win11Phase.Idle;
            _win11IdleDetail = ok ? "✅ 已卸载 ISO。" : "⚠️ 卸载完成（可能有残留）。";
            ApplyWin11Ui();
            LogService.Log($"卸载 ISO: {(ok ? "成功" : "部分成功")}", "Win11升级");
        }
        catch (Exception ex)
        {
            _win11Phase = Win11Phase.Idle;
            _win11Error = $"❌ 卸载失败: {ex.Message}";
            ApplyWin11Ui();
        }
    }

    // ============================================================
    // 挂载 / 卸载 ISO
    // ============================================================
    private static async Task<string?> MountIsoAsync(string isoPath)
    {
        var escapedPath = isoPath.Replace("'", "''");

        var script = $@"
$ErrorActionPreference = 'Stop'
$image = Mount-DiskImage -ImagePath '{escapedPath}' -PassThru
$volume = $null
for ($i = 0; $i -lt 12; $i++) {{
    $volume = $image | Get-Volume
    if ($volume -and $volume.DriveLetter) {{ break }}
    Start-Sleep -Milliseconds 250
}}
if ($volume -and $volume.DriveLetter) {{ Write-Output ('DRIVE|' + $volume.DriveLetter) }}
";

        var (exitCode, output, error) = await RunPowerShellAsync(script);
        if (exitCode != 0)
        {
            LogService.Log($"Mount-DiskImage 失败: {error}", "Win11升级");
            return null;
        }

        foreach (var raw in (output ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("DRIVE|"))
            {
                var d = line["DRIVE|".Length..].Trim();
                if (d.Length > 0) return d[..1].ToUpperInvariant();
            }
        }
        return FindMountedIsoDrive();
    }

    /// <summary>卸载当前挂载的 ISO（知道路径就精准卸；不知道就从 CIM 里找已挂载 ISO 逐个卸）</summary>
    private async Task<bool> UnmountKnownIsoAsync()
    {
        try
        {
            var escaped = (_win11IsoPath ?? "").Replace("'", "''");
            var script = $@"
$ErrorActionPreference = 'Stop'
$n = 0
if ('{escaped}' -ne '') {{
    Dismount-DiskImage -ImagePath '{escaped}'
    $n = 1
}} else {{
    $imgs = Get-CimInstance -Namespace root/Microsoft/Windows/Storage -ClassName MSFT_DiskImage |
            Where-Object {{ $_.Attached -and $_.ImagePath -like '*.iso' }}
    foreach ($img in $imgs) {{ Dismount-DiskImage -ImagePath $img.ImagePath; $n++ }}
}}
if ($n -eq 0) {{ Write-Output 'NONE' }} else {{ Write-Output 'OK' }}
";
            var (exitCode, output, error) = await RunPowerShellAsync(script);
            if (exitCode != 0) LogService.Log($"Dismount-DiskImage 失败: {error}", "Win11升级");
            return exitCode == 0 && !(output ?? "").Contains("NONE");
        }
        catch { return false; }
    }

    // ============================================================
    // 启动 setup.exe /product server
    // ============================================================
    private static async Task<bool> RunSetupAsync(string driveLetter)
    {
        try
        {
            var setupPath = $"{driveLetter}:\\setup.exe";
            if (!File.Exists(setupPath))
            {
                LogService.Log($"找不到 {setupPath}", "Win11升级");
                return false;
            }

            var psi = new ProcessStartInfo
            {
                FileName = setupPath,
                Arguments = "/product server",
                UseShellExecute = true,
                Verb = "runas"
            };

            var proc = Process.Start(psi);
            LogService.Log($"已启动 setup.exe /product server (PID={proc?.Id})", "Win11升级");

            return await Task.FromResult(proc != null);
        }
        catch (Exception ex)
        {
            LogService.Log($"启动 setup.exe 失败: {ex.Message}", "Win11升级");
            return false;
        }
    }

    // ============================================================
    // PowerShell 执行辅助
    // ============================================================
    private static async Task<(int exitCode, string stdout, string stderr)> RunPowerShellAsync(string script)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{script.Replace("\"", "\\\"")}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null)
                return (-1, "", "进程启动失败");

            var stdout = await proc.StandardOutput.ReadToEndAsync();
            var stderr = await proc.StandardError.ReadToEndAsync();

            await proc.WaitForExitAsync();

            return (proc.ExitCode, stdout, stderr);
        }
        catch (Exception ex)
        {
            return (-1, "", ex.Message);
        }
    }

    // ============================================================
    // 管理员检查（只 Windows 有效）
    // ============================================================
    [SupportedOSPlatform("windows")]
    private static bool IsAdministratorWindows()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
