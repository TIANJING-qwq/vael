using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace SBtools.Views;

/// <summary>
/// 开屏（ClassIsland 式简洁启动页）：
///   图标 + 名称 + 旋转加载圈 + 当前步骤状态（n）+ 底部版本信息 + 贴底细进度条。
/// 进度由 App 的真实初始化节点推进；主窗口在启动页淡出关闭之后才显示，避免两窗重叠。
/// </summary>
public partial class SplashWindow : Window
{
    private const double MinDisplayMs = 800;
    private const double ReadyHoldMs = 90;
    private const double DismissMs = 180;

    private static SplashWindow? _instance;
    private static bool _testPlaying;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = new();
    private readonly ScaleTransform _barScale = new(0, 1);

    private double _progress;
    private double _target;
    private string _status = "正在初始化运行环境";
    private int _step = 1;
    private bool _dismissing;
    private bool _fading;

    public SplashWindow()
    {
        InitializeComponent();

        BarFill.RenderTransform = _barScale;
        StatusText.Text = $"{_status}（{_step}）";
        VersionText.Text = BuildVersionText();

        _timer.Tick += OnTick;

        Opened += (_, _) =>
        {
            _clock.Restart();
            _timer.Start();
        };
        Closed += (_, _) => { try { _timer.Stop(); } catch { } };
    }

    private static string BuildVersionText()
    {
        try
        {
            var v = typeof(SplashWindow).Assembly.GetName().Version;
            var ver = v != null ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.8.0";
            var dotnet = $"{Environment.Version.Major}.{Environment.Version.Minor}";
            return $"Vael {ver} · .NET {dotnet} · Avalonia 11.3";
        }
        catch { return "Vael"; }
    }

    // ============================================================
    // 对外 API
    // ============================================================
    public static void ShowSplash()
    {
        try { _instance?.Close(); } catch { }
        _instance = null;

        var w = new SplashWindow();
        _instance = w;
        w.Show();
    }

    /// <summary>推进进度（0..1）并更新「正在…」状态文案（步数自动 +1）</summary>
    public static void SetProgress(double value, string? status = null)
    {
        var inst = _instance;
        if (inst == null) return;

        void Apply()
        {
            inst._target = Math.Clamp(value, 0, 1);
            if (!string.IsNullOrWhiteSpace(status) && status != inst._status)
            {
                inst._status = status!;
                inst._step++;
            }
        }

        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    /// <summary>进度到 100% → 短暂停顿 → 淡出关闭。调用方随后再显示主窗口。</summary>
    public static async Task DismissAsync()
    {
        var inst = _instance;
        if (inst == null || inst._dismissing) return;

        inst._dismissing = true;
        inst._target = 1;

        try
        {
            var elapsed = inst._clock.Elapsed.TotalMilliseconds;
            if (elapsed < MinDisplayMs) await Task.Delay((int)(MinDisplayMs - elapsed));

            for (int i = 0; i < 200 && inst._progress < 0.99; i++)
                await Task.Delay(16);

            await Task.Delay((int)ReadyHoldMs);

            inst._fading = true;
            inst._timer.Stop();

            inst.Root.Transitions = new Transitions
            {
                new DoubleTransition
                {
                    Property = Visual.OpacityProperty,
                    Duration = TimeSpan.FromMilliseconds(DismissMs),
                    Easing = new ExponentialEaseOut()
                }
            };
            inst.Root.Opacity = 0;

            await Task.Delay((int)DismissMs + 40);
        }
        catch { }
        finally
        {
            try { inst._timer.Stop(); } catch { }
            try { inst.Close(); } catch { }
            if (ReferenceEquals(_instance, inst)) _instance = null;
        }
    }

    /// <summary>实验室「测试动画」：按真实节奏播一遍启动页。</summary>
    public static async Task PlayTestAsync()
    {
        if (_testPlaying) return;
        _testPlaying = true;
        try
        {
            await DismissAsync();
            ShowSplash();
            await Task.Delay(450);
            SetProgress(0.34, "正在载入桌面组件");
            await Task.Delay(550);
            SetProgress(0.62, "正在加载插件");
            await Task.Delay(550);
            SetProgress(0.84, "正在构建主界面");
            await Task.Delay(450);
            SetProgress(0.95, "正在连接插件与通知服务");
            await DismissAsync();
        }
        finally { _testPlaying = false; }
    }

    // ============================================================
    // 每帧
    // ============================================================
    private void OnTick(object? sender, EventArgs e)
    {
        if (_fading) return;

        double t = _clock.Elapsed.TotalSeconds;

        // 窗口快速淡入（不抢戏）
        Root.Opacity = Math.Min(1, t / 0.16);

        // 旋转加载圈
        Spinner.RenderTransform = new RotateTransform((t * 300) % 360);

        // 进度平滑
        _progress += (_target - _progress) * 0.12;
        if (_target >= 0.999 && _progress > 0.992) _progress = 1;
        _progress = Math.Clamp(_progress, 0, 1);
        _barScale.ScaleX = _progress;

        // 状态文案：正在…（n）
        string text;
        if (_progress >= 0.999) text = "准备就绪";
        else text = $"{_status}（{_step}）";
        if (StatusText.Text != text) StatusText.Text = text;
    }
}
