using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using System;
using System.Threading.Tasks;

namespace SBtools.Views;

/// <summary>
/// 安装（更新）前的杀毒软件提醒。
/// 火绒把 SBtools.dll 误判为 HEUR:Trojan/Distool.a，安装时会隔离它 → 安装器回滚；
/// 所以在启动安装器前必须先提醒用户关闭杀软 / 加信任区，并勾选确认后才继续。
/// </summary>
public partial class UpdateWarningDialog : Window
{
    private bool _allowClose;
    private bool _closingAnimated;

    public UpdateWarningDialog()
    {
        InitializeComponent();

        try { PathText.Text = $"当前 Vael 目录：{AppContext.BaseDirectory.TrimEnd(System.IO.Path.DirectorySeparatorChar)}"; }
        catch { }

        RootCard.Opacity = 0;
        RootCard.RenderTransform = TransformOperations.Parse("scale(0.92)");

        Opened += async (_, _) =>
        {
            await Task.Delay(30);
            RootCard.Opacity = 1;
            RootCard.RenderTransform = TransformOperations.Parse("scale(1.0)");
        };

        Closing += async (_, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;

            if (_closingAnimated) return;
            _closingAnimated = true;

            RootCard.Opacity = 0;
            RootCard.RenderTransform = TransformOperations.Parse("scale(0.92)");

            await Task.Delay(200);
            _allowClose = true;
            Close(false); // 关闭按钮 / Alt+F4 = 取消
        };
    }

    private void RootCard_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            Avalonia.StyledElement? el = e.Source as Avalonia.StyledElement;
            while (el != null)
            {
                if (el is Button || el is CheckBox) return;
                el = el.Parent;
            }

            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }
        catch { }
    }

    private void AckBox_Changed(object? sender, RoutedEventArgs e)
    {
        if (ContinueButton != null)
            ContinueButton.IsEnabled = AckBox.IsChecked == true;
    }

    private async void CancelButton_Click(object? sender, RoutedEventArgs e) => await CloseWithAnimationAsync(false);

    private async void ContinueButton_Click(object? sender, RoutedEventArgs e) => await CloseWithAnimationAsync(true);

    private async Task CloseWithAnimationAsync(bool result)
    {
        if (_allowClose) return;
        if (_closingAnimated) return;
        _closingAnimated = true;

        RootCard.Opacity = 0;
        RootCard.RenderTransform = TransformOperations.Parse("scale(0.92)");

        await Task.Delay(200);
        _allowClose = true;
        Close(result);
    }
}
