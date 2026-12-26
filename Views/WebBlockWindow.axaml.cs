using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using System;
using System.Threading.Tasks;

namespace SBtools.Views;

/// <summary>
/// 拦截提示页：开启「限制浏览器访问网页」后，检测到浏览器窗口时弹出。
/// 左 33% 图（webblock-left）+ 右侧英文标题「Web access has been disabled by your administrator」
/// + 中文小字；顶部为拒绝网站的标题图片（webblock-title）。
/// </summary>
public partial class WebBlockWindow : Window
{
    public WebBlockWindow()
    {
        InitializeComponent();

        RootCard.Opacity = 0;
        RootCard.RenderTransform = TransformOperations.Parse("scale(0.985)");
        RootCard.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(260),
                Easing = new ExponentialEaseOut(),
            },
            new TransformOperationsTransition
            {
                Property = RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(320),
                Easing = new CubicEaseOut(),
            },
        };
        Opened += async (_, _) =>
        {
            await Task.Delay(20);
            RootCard.Opacity = 1;
            RootCard.RenderTransform = TransformOperations.Parse("scale(1)");
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private void RootCard_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }
        catch { }
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e) => Close();
}
