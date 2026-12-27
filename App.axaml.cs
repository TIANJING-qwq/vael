using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using FluentAvalonia.Styling;
using SBtools.Controls;
using SBtools.Models;
using SBtools.Plugins;
using SBtools.Services;
using SBtools.Views;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SBtools;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        ApplyTheme(ConfigManager.Instance.ThemeMode);
        ToastHost.AutoCollapseOnNew = ConfigManager.Instance.AutoCollapseOnNewToast;

        // 修复旧版自启动注册项
        try { AutoStartManager.RepairIfNeeded(); } catch { }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var args = Environment.GetCommandLineArgs();
            bool isAutoStart = args.Any(a =>
                a.Equals("--autostart", StringComparison.OrdinalIgnoreCase));
            // ★ 静默更新重启时带 --background：保持后台（不弹主窗口），不管 AutoStartMinimized 怎么设
            bool isBackground = args.Any(a =>
                a.Equals("--background", StringComparison.OrdinalIgnoreCase));

            bool startMinimized = (isAutoStart && ConfigManager.Instance.AutoStartMinimized) || isBackground;

            LogService.Log(
                $"启动参数: [{string.Join(" ", args)}], " +
                $"isAutoStart={isAutoStart}, isBackground={isBackground}, " +
                $"AutoStartMinimized={ConfigManager.Instance.AutoStartMinimized}, " +
                $"startMinimized={startMinimized}",
                "启动");

            if (startMinimized)
            {
                // ★ 关键修复：
                // 不设置 desktop.MainWindow —— 避免某些 Avalonia 版本自动 Show()
                // 只保留 MainWindow 内部的静态 _instance 引用，供托盘使用
                var window = new MainWindow(startMinimized);
                try { PluginManager.Instance.LoadAll(); } catch (Exception ex) { LogService.Log($"插件加载失败: {ex.Message}", "插件"); }
                LogService.Log("自启动静默模式：不设置 MainWindow，主窗口不显示", "启动");
            }
            else if (!ConfigManager.Instance.StartupAnimationEnabled)
            {
                // 关闭「启动动画」：直接构建并显示主窗口
                var window = new MainWindow(startMinimized);
                // ★ 插件在主窗口就绪后加载（此时 UI 线程可用，插件可安全注册选项卡/卡片）
                try { PluginManager.Instance.LoadAll(); } catch (Exception ex) { LogService.Log($"插件加载失败: {ex.Message}", "插件"); }
                desktop.MainWindow = window;
                window.Show();
            }
            else
            {
                // ★ 开屏：先显示启动页（图标 + 名称 + 当前状态 + 进度条）；
                //   等启动页淡出关闭后**再**显示主窗口 —— 不再「主窗口出现、动画还在播」
                try
                {
                    SplashWindow.ShowSplash();
                    SplashWindow.SetProgress(0.10, "正在初始化运行环境");
                    Dispatcher.UIThread.Post(() => RunSplashStartupAsync(desktop), DispatcherPriority.Loaded);
                }
                catch (Exception ex)
                {
                    LogService.Log($"开场动画启动失败: {ex.Message}", "启动");
                    var window = new MainWindow(startMinimized);
                    try { PluginManager.Instance.LoadAll(); } catch { }
                    desktop.MainWindow = window;
                    window.Show();
                }
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>带启动页的启动流程：分步构建 → 启动页淡出关闭 → 才显示主窗口（顺序不重叠）</summary>
    private static async void RunSplashStartupAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        MainWindow? window = null;
        try
        {
            await Task.Delay(50); // 先让启动页画出首帧
            SplashWindow.SetProgress(0.30, "正在载入桌面组件");
            await Task.Delay(1);
            window = new MainWindow(false);
            SplashWindow.SetProgress(0.60, "正在加载插件");
            await Task.Delay(1);
            try { PluginManager.Instance.LoadAll(); } catch (Exception ex) { LogService.Log($"插件加载失败: {ex.Message}", "插件"); }
            SplashWindow.SetProgress(0.84, "正在构建主界面");
            await Task.Delay(1);
            SplashWindow.SetProgress(0.95, "正在连接插件与通知服务");
            await SplashWindow.DismissAsync();   // 100% → 淡出关闭
        }
        catch (Exception ex)
        {
            LogService.Log($"启动流程异常: {ex.Message}", "启动");
            try { await SplashWindow.DismissAsync(); } catch { }
        }

        try
        {
            window ??= new MainWindow(false);
            desktop.MainWindow = window;
            window.Show();
            try { window.Activate(); } catch { }
        }
        catch (Exception ex) { LogService.Log($"显示主窗口失败: {ex.Message}", "启动"); }
    }

    public static void ApplyTheme(string mode)
    {
        if (Current == null) return;

        var variant = mode switch
        {
            "Light" => ThemeVariant.Light,
            "Dark"  => ThemeVariant.Dark,
            _       => ThemeVariant.Default,
        };

        Current.RequestedThemeVariant = variant;

        foreach (var style in Current.Styles)
        {
            if (style is FluentAvaloniaTheme fa)
                fa.PreferSystemTheme = (mode == "Default");
        }

        LogService.Log($"主题已切换为: {mode}", "主题");
    }
}