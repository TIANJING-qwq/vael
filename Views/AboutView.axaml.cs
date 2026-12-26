using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using SBtools.Models;
using SBtools.Services;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace SBtools.Views;

/// <summary>
/// 关于页：模仿「原音HQ播放器」关于页的简洁样式——
/// 居中品牌头 + 信息行卡片（应用信息 / 制作人员可展开）。去掉浮夸的极光横幅。
/// </summary>
public partial class AboutView : UserControl
{
    private const string GitHubUrl = "https://github.com/TIANJING-qwq/Vael";

    private bool _played;
    private bool _isCheckingUpdate;

    private static string DisplayVersion
    {
        get
        {
            try
            {
                var v = typeof(AboutView).Assembly.GetName().Version;
                return v != null ? $"v{v.Major}.{v.Minor}.{v.Build}" : "v0.0.0";
            }
            catch { return "v0.0.0"; }
        }
    }

    public AboutView()
    {
        InitializeComponent();

        LoadCreditImages();

        // 可展开行箭头：旋转用 CubicEaseOut（无过冲）
        foreach (var chev in new[] { AppInfoChevron, CreditsChevron })
        {
            chev.Transitions = new Transitions
            {
                new TransformOperationsTransition
                {
                    Property = RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(240),
                    Easing = new CubicEaseOut(),
                },
            };
        }

        // ── 入场初始态（透明 + 下移；Exponential/Cubic 无过冲缓动） ──
        Prep(AppIconWrap, 0, 420, 520);
        Prep(ChineseName, 8);
        Prep(LineDesc, 8);
        Prep(LineSub, 8);
        Prep(RowApp, 14);
        Prep(RowCredits, 14);
        Prep(RowLicense, 14);
        Prep(RowUpdate, 14);
        Prep(RowLog, 14);
        Prep(RowConfig, 14);
        Prep(FooterNote, 6);

        LineVersion.Text = DisplayVersion;
        UpdateStatusText.Text = LocalizationService.IsEnglish ? $"Current version {DisplayVersion} · check for updates" : $"当前版本 {DisplayVersion} · 检查是否有新版本";

        // 隐藏彩蛋：连点图标 5 次
        AppIconWrap.PointerPressed += Logo_PointerPressed;

        AttachedToVisualTree += async (_, __) =>
        {
            if (_played) return;
            _played = true;
            await PlayAnimationAsync();
        };
    }

    // ============================================================
    // 入场动画工具
    // ============================================================
    private static void Prep(Control c, double y = 14, int opacityMs = 460, int moveMs = 560)
    {
        c.Opacity = 0;
        c.RenderTransform = TransformOperations.Parse($"translateY({y}px)");
        c.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(opacityMs),
                Easing = new ExponentialEaseOut(),
            },
            new TransformOperationsTransition
            {
                Property = RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(moveMs),
                Easing = new CubicEaseOut(),
            },
        };
    }

    private static void Show(Control c, double opacity = 1)
    {
        c.Opacity = opacity;
        c.RenderTransform = TransformOperations.Parse("translateY(0px)");
    }

    private async Task PlayAnimationAsync()
    {
        // 品牌头 → 六行信息依次浮入
        Show(AppIconWrap);
        await Task.Delay(110);
        Show(ChineseName);
        await Task.Delay(45);
        Show(LineDesc);
        Show(LineSub);
        await Task.Delay(110);
        Show(RowApp);
        await Task.Delay(55);
        Show(RowCredits);
        await Task.Delay(55);
        Show(RowLicense);
        await Task.Delay(55);
        Show(RowUpdate);
        await Task.Delay(55);
        Show(RowLog);
        await Task.Delay(55);
        Show(RowConfig);
        await Task.Delay(55);
        Show(FooterNote, 0.3);

        // 入场结束后图标只保留更快的变换过渡（用于彩蛋弹跳）
        try
        {
            AppIconWrap.Transitions = new Transitions
            {
                new TransformOperationsTransition
                {
                    Property = RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(240),
                    Easing = new CubicEaseOut(),
                },
            };
        }
        catch { }
    }

    // ============================================================
    // 可展开行（应用信息 / 制作人员）
    // ============================================================
    private void AppInfoHead_PointerPressed(object? sender, PointerPressedEventArgs e)
        => ToggleExpand(AppInfoBody, AppInfoChevron, e);

    private void CreditsHead_PointerPressed(object? sender, PointerPressedEventArgs e)
        => ToggleExpand(CreditsBody, CreditsChevron, e);

    private void ToggleExpand(Control body, TextBlock chevron, PointerPressedEventArgs e)
    {
        try
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            body.IsVisible = !body.IsVisible;
            chevron.RenderTransform = TransformOperations.Parse(body.IsVisible ? "rotate(180deg)" : "rotate(0deg)");
        }
        catch { }
    }

    // ============================================================
    // 链接 / 文件夹
    // ============================================================
    private void OpenGitHub_Click(object? sender, RoutedEventArgs e) => OpenUrl(GitHubUrl);

    private void OpenLicense_Click(object? sender, RoutedEventArgs e)
        => OpenUrl(GitHubUrl + "/blob/main/LICENSE");

    private void OpenThirdParty_Click(object? sender, RoutedEventArgs e)
        => OpenUrl(GitHubUrl + "/blob/main/THIRD-PARTY-NOTICES.txt");

    private static void OpenUrl(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", url);
            else
                Process.Start("xdg-open", url);
        }
        catch { }
    }

    private void OpenLogFolder_Click(object? sender, RoutedEventArgs e)
        => OpenFolder(Path.Combine(ConfigManager.AppDataDir, "logs"));

    private void OpenConfigFolder_Click(object? sender, RoutedEventArgs e)
        => OpenFolder(ConfigManager.AppDataDir);

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", path);
            else
                Process.Start("xdg-open", path);
        }
        catch (Exception ex)
        {
            LogService.Log($"打开文件夹失败: {ex.Message}", "关于");
            MainWindow.PushToast("打开失败", ex.Message);
        }
    }

    // ============================================================
    // 彩蛋：连点图标 5 次
    // ============================================================
    private int _eggClicks;
    private DateTime _eggLast = DateTime.MinValue;

    private void Logo_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if ((DateTime.Now - _eggLast).TotalSeconds > 2) _eggClicks = 0;
            _eggLast = DateTime.Now;
            if (++_eggClicks < 5) return;
            _eggClicks = 0;

            MainWindow.PushToast("隐藏彩蛋", "你发现了隐藏彩蛋！Vael 感谢你的好奇心～", 6);
            _ = PlayIconEggAsync();
        }
        catch { }
    }

    private async Task PlayIconEggAsync()
    {
        try
        {
            AppIconWrap.RenderTransform = TransformOperations.Parse("scale(1.14) rotate(-6deg)");
            await Task.Delay(220);
            AppIconWrap.RenderTransform = TransformOperations.Parse("scale(1) rotate(0deg)");
        }
        catch { }
    }

    // ============================================================
    // 加载头像图片（多重兜底）
    // ============================================================
    private void LoadCreditImages()
    {
        try
        {
            var tj = this.FindControl<Image>("TJImage");
            if (tj != null)
            {
                var bmp = TryLoadImage("TJ.jpg", "TJ.png", "tj.jpg");
                if (bmp != null) tj.Source = bmp;
            }

            var deep = this.FindControl<Image>("DeepImage");
            if (deep != null)
            {
                var bmp = TryLoadImage("deep.jpg", "deep.png", "Deep.jpg");
                if (bmp != null) deep.Source = bmp;
            }

            var shinecy = this.FindControl<Image>("ShinecyImage");
            if (shinecy != null)
            {
                var bmp = TryLoadImage("x.jpg", "x.png", "shinecy.jpg");
                if (bmp != null) shinecy.Source = bmp;
            }
        }
        catch (Exception ex)
        {
            LogService.Log($"加载头像失败: {ex.Message}", "关于");
        }
    }

    /// <summary>
    /// 尝试多种方式加载图片：AvaloniaResource → 输出目录 → exe 同级目录。
    /// </summary>
    private static Bitmap? TryLoadImage(params string[] candidates)
    {
        foreach (var fileName in candidates)
        {
            try
            {
                var uri = new Uri($"avares://SBtools/Assets/{fileName}");
                if (AssetLoader.Exists(uri))
                {
                    using var stream = AssetLoader.Open(uri);
                    return new Bitmap(stream);
                }
            }
            catch { }

            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Assets", fileName);
                if (File.Exists(path))
                    return new Bitmap(path);
            }
            catch { }

            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Assets", fileName);
                path = Path.GetFullPath(path);
                if (File.Exists(path))
                    return new Bitmap(path);
            }
            catch { }
        }

        return null;
    }

    // ============================================================
    // 彩蛋：头像交互
    // ============================================================
    private void TianjingAvatar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            OpenUrl("https://github.com/TIANJING-qwq");
        }
        catch { }
    }

    private bool _ricePlaying;

    private async void DeepseekAvatar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_ricePlaying) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        _ricePlaying = true;
        try
        {
            var deepPos = DeepImage.TranslatePoint(new Point(0, 0), EggCanvas) ?? new Point(0, 0);
            var shinecyPos = ShinecyImage.TranslatePoint(new Point(0, 0), EggCanvas) ?? new Point(0, 0);

            double dw = DeepImage.Bounds.Width > 0 ? DeepImage.Bounds.Width : 38;
            double sw = ShinecyImage.Bounds.Width > 0 ? ShinecyImage.Bounds.Width : 38;

            // 气泡：放在 deepseek 头像正上方
            Canvas.SetLeft(RiceBubble, deepPos.X + dw / 2 - 58);
            Canvas.SetTop(RiceBubble, deepPos.Y - 36);
            RiceBubble.Opacity = 1;

            // 白饭：从 shinecy 头像飞向 deepseek 头像
            double sx = shinecyPos.X + sw / 2 - 13;
            double sy = shinecyPos.Y + sw / 2 - 13;
            double dx = deepPos.X + dw / 2 - 13;
            double dy = deepPos.Y + dw / 2 - 13;

            Canvas.SetLeft(RiceBowl, sx);
            Canvas.SetTop(RiceBowl, sy);
            RiceBowl.RenderTransform = TransformOperations.Parse("translate(0px, 0px)");
            RiceBowl.Transitions = new Transitions
            {
                new TransformOperationsTransition
                {
                    Property = RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(650),
                    Easing = new ExponentialEaseOut(),
                },
            };
            RiceBowl.Opacity = 1;

            await Task.Delay(60);
            RiceBowl.RenderTransform =
                TransformOperations.Parse($"translate({dx - sx}px, {dy - sy}px)");

            await Task.Delay(720);
            RiceBowl.Opacity = 0;

            await Task.Delay(1500);
            RiceBubble.Opacity = 0;
        }
        catch { }
        finally
        {
            _ricePlaying = false;
        }
    }

    // ============================================================
    // 检查更新
    // ============================================================
    private async void CheckUpdateButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_isCheckingUpdate) return;
        _isCheckingUpdate = true;

        var button = sender as Button;
        if (button != null) button.IsEnabled = false;

        try
        {
            UpdateStatusText.Text = "正在检查更新...";
            LogService.Log("用户点击检查更新", "更新");

            var hasUpdate = await UpdateService.Instance.CheckForUpdatesAsync();

            if (!hasUpdate)
            {
                UpdateStatusText.Text = $"当前已是最新版本（{DisplayVersion}）";
                return;
            }

            // ★ 手动更新：弹窗确认 → 下载（带进度）→ 安装（按安装方式设置）
            var owner = TopLevel.GetTopLevel(this) as Window;
            var version = UpdateService.Instance.LatestVersion ?? "";

            var dialog = new UpdateAvailableDialog(version, UpdateService.Instance.GetChangelog());
            if (owner == null || !await dialog.ShowDialog<bool>(owner))
            {
                UpdateStatusText.Text = "已取消更新";
                return;
            }

            UpdateStatusText.Text = "正在下载更新...";

            // ★ 安装前提醒关闭杀毒软件
            if (!await MainWindow.ConfirmInstallBeforeUpdateAsync())
            {
                UpdateStatusText.Text = "已取消更新（请关闭杀毒软件后重试）";
                return;
            }

            var progress = new UpdateDownloadDialog();
            progress.Show(owner);

            // Windows 下下载完成即由安装器接管并自动重启；其它平台只能手动
            bool downloaded = await UpdateService.Instance.DownloadAsync(silentInstall: false);
            try { await progress.CloseWithAnimationAsync(); } catch { }

            if (!downloaded)
            {
                UpdateStatusText.Text = $"下载失败：{UpdateService.Instance.LastError}";
                MainWindow.PushToast("更新失败", UpdateService.Instance.LastError ?? "下载失败，请稍后重试。");
                return;
            }
            if (OperatingSystem.IsWindows()) return; // 安装器接管中
            UpdateStatusText.Text = "已下载，当前平台请手动安装";
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = $"检查更新异常: {ex.Message}";
            LogService.Log($"检查更新异常: {ex.Message}", "更新");
            MainWindow.PushToast("检查更新异常", ex.Message);
        }
        finally
        {
            if (button != null) button.IsEnabled = true;
            _isCheckingUpdate = false;
        }
    }
}
