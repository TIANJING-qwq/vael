using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using SBtools.Services;
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SBtools.Views;

/// <summary>
/// 「更新完成」提示：桌面右下角淡入的小卡片（无边框透明窗、不抢焦点）。
/// 透明+下移+微缩 → 指数/三次缓出浮入 → 停留 3 秒 → 淡出关闭。
/// 静默更新（/VERYSILENT）装完重启后由 MainWindow 的启动检查触发。
/// </summary>
public class UpdateDoneToastWindow : Window
{
    private const int HoldMs = 3000;
    private const int OutMs = 280;

    private readonly Border _card;

    private UpdateDoneToastWindow(string version)
    {
        bool en = LocalizationService.IsEnglish;

        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        CanResize = false;
        Width = 336;
        Height = 78;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        TransparencyBackgroundFallback = new SolidColorBrush(Color.Parse("#FF14161C"));
        Title = "Vael";

        // ── 卡片 ──
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        };
        brush.GradientStops.Add(new GradientStop(Color.Parse("#FF232B3A"), 0));
        brush.GradientStops.Add(new GradientStop(Color.Parse("#FF131822"), 1));

        _card = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = brush,
            BorderBrush = new SolidColorBrush(Color.Parse("#40FFFFFF")),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 16, 10),
            BoxShadow = BoxShadows.Parse("0 12 28 0 #66000000"),
            Opacity = 0,
            RenderTransform = TransformOperations.Parse("translateY(28px) scale(0.96)"),
            RenderTransformOrigin = new RelativePoint(1, 1, RelativeUnit.Relative),
            Transitions = new Transitions
            {
                new DoubleTransition
                {
                    Property = Visual.OpacityProperty,
                    Duration = TimeSpan.FromMilliseconds(380),
                    Easing = new ExponentialEaseOut(),
                },
                new TransformOperationsTransition
                {
                    Property = Visual.RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(520),
                    Easing = new CubicEaseOut(),
                },
            },
        };

        // 应用图标
        Border? icon = null;
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://SBtools/Assets/app.png"));
            icon = new Border
            {
                Width = 40, Height = 40,
                CornerRadius = new CornerRadius(10),
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new ImageBrush(new Bitmap(stream)) { Stretch = Stretch.UniformToFill },
            };
        }
        catch { }

        var title = new TextBlock
        {
            Text = en ? "Update complete" : "更新完成",
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.Parse("#FFF2F6FF")),
        };
        var sub = new TextBlock
        {
            Text = en ? $"Vael is now on v{version}" : $"Vael 已更新到 v{version}",
            FontSize = 11.5,
            Opacity = 0.65,
            Margin = new Thickness(0, 2, 0, 0),
            Foreground = new SolidColorBrush(Color.Parse("#FFD7E3F7")),
        };
        var texts = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 1,
        };
        texts.Children.Add(title);
        texts.Children.Add(sub);

        var check = new Border
        {
            Width = 24, Height = 24,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.Parse("#FF2E8B57")),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "✓",
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 10,
        };
        if (icon != null) grid.Children.Add(icon);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);
        Grid.SetColumn(check, 2);
        grid.Children.Add(check);

        _card.Child = grid;
        Content = _card;

        Opened += async (_, _) =>
        {
            try
            {
                // 去掉 DWM 给无边框透明窗默认描的亮边
                var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (hwnd != IntPtr.Zero)
                {
                    int none = unchecked((int)0xFFFFFFFE);
                    _ = DwmSetWindowAttribute(hwnd, 34, ref none, 4);
                }
            }
            catch { }

            try
            {
                await Task.Delay(40);
                _card.Opacity = 1;
                _card.RenderTransform = TransformOperations.Parse("translateY(0px) scale(1)");
                await Task.Delay(HoldMs);
                _card.Opacity = 0;
                _card.RenderTransform = TransformOperations.Parse("translateY(10px) scale(0.98)");
                await Task.Delay(OutMs);
            }
            catch { }

            try { Close(); } catch { }
        };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>在桌面右下角显示「更新完成」小提示（3 秒后淡出）</summary>
    public static void Show(string? version)
    {
        try
        {
            var w = new UpdateDoneToastWindow(string.IsNullOrEmpty(version) ? "?" : version);

            // 定位到工作区右下角（任务栏之上），留 14px 边距
            var screen = w.Screens.Primary;
            if (screen != null)
            {
                var scale = screen.Scaling <= 0 ? 1 : screen.Scaling;
                var wa = screen.WorkingArea;
                var pxW = (int)Math.Round(w.Width * scale);
                var pxH = (int)Math.Round(w.Height * scale);
                var margin = (int)Math.Round(14 * scale);
                w.Position = new PixelPoint(wa.Right - pxW - margin, wa.Bottom - pxH - margin);
            }

            w.Show();
        }
        catch { }
    }
}
