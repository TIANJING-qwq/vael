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
using Avalonia.Threading;
using SBtools.Models;
using SBtools.Services;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace SBtools.Views;

public partial class AboutView : UserControl
{
    private const string GitHubUrl = "https://github.com/TIANJING-qwq/Vael";

    private bool _played;
    private bool _isCheckingUpdate;

    // 极光（主视觉光斑）缓慢往返漂移
    private DispatcherTimer? _auroraTimer;
    private bool _auroraOn;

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

    // ============================================================
    // 🥚 彩蛋：连点 Logo 5 次 → 字母波浪跳动 + 变色（结束后恢复原样）
    // ============================================================
    private int _eggClicks;
    private DateTime _eggLast = DateTime.MinValue;
    private bool _eggPlaying;

    private void Logo_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // 2 秒内连点才累计
        if ((DateTime.Now - _eggLast).TotalSeconds > 2)
            _eggClicks = 0;
        _eggLast = DateTime.Now;

        if (++_eggClicks < 5 || _eggPlaying) return;
        _eggClicks = 0;
        _eggPlaying = true;

        PlayEasterEgg();
    }

    private void PlayEasterEgg()
    {
        var letters = new[] { Letter0, Letter1, Letter2, Letter3 };
        var colors = new[]
        {
            Brush.Parse("#FF6B6B"),
            Brush.Parse("#FFC24D"),
            Brush.Parse("#5BD75B"),
            Brush.Parse("#60CDFF"),
        };

        // 记住原状态（结束后必须还原，否则字标会一直保持彩虹色）
        var originals = new IBrush?[letters.Length];
        var savedTransitions = new Transitions?[letters.Length];
        for (int i = 0; i < letters.Length; i++)
        {
            originals[i] = letters[i].Foreground;
            savedTransitions[i] = letters[i].Transitions;
            letters[i].Transitions = null; // 波浪动画自己逐帧算，不让过渡插值拖慢
        }

        var sw = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        const int perLetterMs = 420;
        const int staggerMs = 90;

        void Restore()
        {
            for (int i = 0; i < letters.Length; i++)
            {
                letters[i].RenderTransform = null;
                letters[i].Foreground = originals[i];
                letters[i].Transitions = savedTransitions[i];
            }
        }

        timer.Tick += (_, _) =>
        {
            try
            {
                int elapsed = (int)sw.Elapsed.TotalMilliseconds;
                bool done = true;

                for (int i = 0; i < letters.Length; i++)
                {
                    int t = elapsed - i * staggerMs;
                    if (t < 0) { done = false; continue; }
                    if (t > perLetterMs)
                    {
                        letters[i].RenderTransform = null;
                        continue;
                    }
                    done = false;

                    // 一个完整正弦波：上浮 → 回落（无过冲）
                    double phase = t / (double)perLetterMs;
                    double bounce = Math.Sin(phase * Math.PI) * 14;
                    letters[i].RenderTransform =
                        TransformOperations.Parse($"translateY({bounce:0.##}px)");
                }

                // 颜色轮换（跳动期间）
                if (elapsed % 150 < 16)
                {
                    for (int i = 0; i < letters.Length; i++)
                        letters[i].Foreground = colors[(i + elapsed / 150) % 4];
                }

                if (done)
                {
                    timer.Stop();
                    Restore();
                    _eggPlaying = false;
                }
            }
            catch
            {
                timer.Stop();
                Restore();
                _eggPlaying = false;
            }
        };

        timer.Start();
        MainWindow.PushToast("隐藏彩蛋", "你发现了隐藏彩蛋！Vael 感谢你的好奇心～", 6);
    }

    public AboutView()
    {
        InitializeComponent();

        // ★ 彩蛋：连点 Logo 5 次
        TitlePanel.PointerPressed += Logo_PointerPressed;

        // ★ 加载制作人员头像（容错，失败不崩）
        LoadCreditImages();

        // ── 入场初始态：透明 + 下移，配非线性过渡（全部用 Cubic / Exponential，无过冲） ──
        Prep(BannerCard, 22, 520, 700);
        Prep(AppIcon, 0);
        foreach (var l in new[] { Letter0, Letter1, Letter2, Letter3 })
        {
            l.Opacity = 0;
            l.RenderTransform = TransformOperations.Parse("translateY(26px)");
            l.Transitions = new Transitions
            {
                new DoubleTransition
                {
                    Property = OpacityProperty,
                    Duration = TimeSpan.FromMilliseconds(420),
                    Easing = new ExponentialEaseOut(),
                },
                new TransformOperationsTransition
                {
                    Property = RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(560),
                    Easing = new CubicEaseOut(),
                },
            };
        }
        Prep(ChineseName, 8);
        Prep(LineDesc, 8);
        Prep(BadgeRow, 8);
        Prep(MetaStrip, 10);
        Prep(CreditsSection, 18);
        Prep(Profile0, 12);
        Prep(Profile1, 12);
        Prep(Profile2, 12);
        Prep(ButtonRow, 12);
        Prep(UpdateStatusText, 6);
        Prep(FooterNote, 6);

        LineVersion.Text = DisplayVersion;

        AttachedToVisualTree += async (_, __) =>
        {
            if (_played) return;
            _played = true;
            await PlayAnimationAsync();
        };
        DetachedFromVisualTree += (_, __) => StopAurora();
    }

    // ============================================================
    // 入场动画工具：Prep（隐藏+下移+过渡） / Show（回到目标值）
    // ============================================================
    private static void Prep(Control c, double y = 16, int opacityMs = 480, int moveMs = 620)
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

    // ============================================================
    // 极光：让主视觉的光斑缓慢呼吸（SineInOut，6s 往返）
    // ============================================================
    private void StartAurora()
    {
        if (_auroraTimer != null) return;
        _auroraTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.6) };
        _auroraTimer.Tick += (_, _) => ToggleAurora();
        _auroraTimer.Start();
    }

    private void StopAurora()
    {
        try { _auroraTimer?.Stop(); } catch { }
        _auroraTimer = null;
    }

    private void ToggleAurora()
    {
        try
        {
            _auroraOn = !_auroraOn;
            GlowA.RenderTransform = TransformOperations.Parse(_auroraOn ? "translate(36px, 18px)" : "translate(0px, 0px)");
            GlowB.RenderTransform = TransformOperations.Parse(_auroraOn ? "translate(-28px, -16px)" : "translate(0px, 0px)");
            GlowC.RenderTransform = TransformOperations.Parse(_auroraOn ? "translate(-20px, 26px)" : "translate(0px, 0px)");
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
            // 1) 从 Avalonia 资源加载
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

            // 2) 从 exe 输出目录的 Assets 文件夹加载
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Assets", fileName);
                if (File.Exists(path))
                    return new Bitmap(path);
            }
            catch { }

            // 3) 从项目源码目录加载（开发时）
            try
            {
                var path = Path.Combine(
                    AppContext.BaseDirectory,
                    "..", "..", "..", "Assets", fileName);
                path = Path.GetFullPath(path);
                if (File.Exists(path))
                    return new Bitmap(path);
            }
            catch { }
        }

        return null;
    }

    // ============================================================
    // 入场编排：主视觉 → 字标逐字 → 标牌 → 元信息 → 成员卡逐张 → 操作区
    // ============================================================
    private async Task PlayAnimationAsync()
    {
        // 1) 整卡浮入 + 极光开始漂移
        Show(BannerCard);
        StartAurora();
        await Task.Delay(240);

        // 2) 图标 → 标题字母逐字上浮
        Show(AppIcon);
        await Task.Delay(70);
        foreach (var l in new[] { Letter0, Letter1, Letter2, Letter3 })
        {
            Show(l);
            await Task.Delay(60);
        }
        await Task.Delay(140);

        // 3) 副标题 / 标牌
        Show(ChineseName, 0.72);
        Show(LineDesc, 0.88);
        await Task.Delay(90);
        Show(BadgeRow);
        await Task.Delay(150);

        // 4) 元信息条
        Show(MetaStrip, 0.8);
        await Task.Delay(90);

        // 5) 制作人员卡 → 三张成员卡依次浮起
        Show(CreditsSection);
        await Task.Delay(170);
        Show(Profile0);
        await Task.Delay(85);
        Show(Profile1);
        await Task.Delay(85);
        Show(Profile2);
        await Task.Delay(190);

        // 6) 底部操作区
        Show(ButtonRow);
        await Task.Delay(110);
        Show(UpdateStatusText, 0.6);
        Show(FooterNote, 0.32);
    }

    // ============================================================
    // 彩蛋：头像交互
    // ============================================================
    private void TianjingAvatar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            Process.Start(new ProcessStartInfo("https://github.com/TIANJING-qwq")
            {
                UseShellExecute = true,
            });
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

            // 气泡：放在 deepseek 头像正上方
            Canvas.SetLeft(RiceBubble, deepPos.X + 36 - 60);
            Canvas.SetTop(RiceBubble, deepPos.Y - 44);
            RiceBubble.Opacity = 1;

            // 白饭：从 shinecy 头像飞向 deepseek 头像
            double sx = shinecyPos.X + 36 - 15;
            double sy = shinecyPos.Y + 36 - 15;
            double dx = deepPos.X + 36 - 15;
            double dy = deepPos.Y + 36 - 15;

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
    // GitHub
    // ============================================================
    private void GitHubButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(GitHubUrl) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", GitHubUrl);
            else
                Process.Start("xdg-open", GitHubUrl);
        }
        catch { }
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
