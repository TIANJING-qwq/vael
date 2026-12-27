using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using SBtools.Controls;
using SBtools.Models;
using SBtools.Services;
using SBtools.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SBtools;

public partial class MainWindow : Window
{
    internal static MainWindow? _instance;
    private static PlaybackScheduler? _scheduler;
    private TrayIcon? _trayIcon;

    private bool _reallyQuit;
    private bool _closingDialogShown;
    private bool _isHiddenToTray;

    private Window? _playerWindow;

    private static bool _isAutoChecking = true;
    private bool _updateInProgress;

    private bool _windowShown;

    public MainWindow() : this(false) { }

    public MainWindow(bool startMinimized)
    {
        InitializeComponent();
        _instance = this;

        ApplyPlatformAvailability();

        WindowBackdropService.Apply(this, ConfigManager.Instance.WindowBackdrop);

        if (startMinimized)
        {
            Opacity = 1;
            if (RootGrid != null)
                RootGrid.RenderTransform = TransformOperations.Parse("scale(1.0)");
            _windowShown = false;
        }
        else
        {
            Opacity = 0;
            if (RootGrid != null)
                RootGrid.RenderTransform = TransformOperations.Parse("scale(0.97)");
            _windowShown = true;
        }

        NavView.SelectedItem = NavView.MenuItems[0];
        ContentFrame.Navigate(typeof(FeaturesView));

        // ★ Frame 真正换页后再扫描挂钩下拉动画（Navigate 延迟换内容）
        //   入场动画与返回键状态也必须在这里更新，否则会动到旧页/恒亮
        ContentFrame.GetObservable(ContentProperty)
            .Subscribe(page =>
            {
                PopupAnimator.HookAll(page as Visual);
                AnimateContentIn();
                UpdateBackButtonState();
                if (page is Views.SettingsView sv) sv.OnEnter();
                // ★ 全局多语：页面换好后按当前语言翻译视觉树（含延迟绑定出来的文本）
                LocalizationService.ApplyTo(page as Visual);
                Dispatcher.UIThread.Post(() => LocalizationService.ApplyTo(page as Visual), DispatcherPriority.Loaded);
                Dispatcher.UIThread.Post(() => LocalizationService.ApplyTo(this), DispatcherPriority.Background);
            });

        LocalizationService.LanguageChanged += OnLanguageChanged;

        // ★ 全局多语：英文模式下定时重新翻译整窗文本（覆盖动态赋值 / 虚拟化列表新生成的元素）
        var locTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        locTimer.Tick += (_, _) =>
        {
            if (!LocalizationService.IsEnglish) return;
            try
            {
                LocalizationService.ApplyTo(this);
                if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime dl)
                {
                    foreach (var w in dl.Windows)
                        if (!ReferenceEquals(w, this)) LocalizationService.ApplyTo(w);
                }
            }
            catch { }
        };
        locTimer.Start();

        _scheduler = new PlaybackScheduler(OnScheduleStart, OnScheduleStop);
        ApplyScheduleConfig();

        // ★ 若「限制浏览器访问网页」开着：重新开始监视浏览器窗口（防火墙规则本身会持久保留）
        try { WebBlockService.StartIfEnabled(); } catch { }

        // 桌面小组件（延迟到启动动画结束后再显示，避免启动期黑框/无响应）+ 会话恢复
        // ★ 用 DispatcherTimer 而非 Post(Loaded)：静默开机启动时主窗口从不 Show，
        //   Loaded 优先级的队列不会被泵 → 小组件永远不恢复（旧 bug）
        var widgetRestoreTimer = new Avalonia.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3),
        };
        widgetRestoreTimer.Tick += (_, _) =>
        {
            widgetRestoreTimer.Stop();
            try
            {
                SimpleWidgetWindow.RestoreSession();
                LogService.Log($"小组件会话已恢复（{SimpleWidgetWindow.OpenCount} 个）", "小组件");
            }
            catch (Exception ex) { LogService.Log($"小组件恢复失败: {ex.Message}", "小组件"); }
            try { if (DockWindow.ShouldRestore) DockWindow.ShowOrCreate(); } catch (Exception ex) { LogService.Log($"Dock 恢复失败: {ex.Message}\n{ex.StackTrace}", "小组件"); } // Aqua Dock 会话恢复
        };
        widgetRestoreTimer.Start();
        // 退出时兜底保存小组件会话
        Closing += (_, _) => { try { SimpleWidgetWindow.SaveSession(); } catch { } };

        this.AddHandler(
            PointerReleasedEvent,
            OnGlobalPointerReleased,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);

        SetupTrayIcon();
        InitNetworkMonitor();
        InitUpdateService();

        LocalIpcServer.Instance.Start();

        Closing += OnWindowClosing;

        Opened += async (_, _) =>
        {
            // 窗口已显示、句柄可用时，重新应用一次背景材质（确保 DWM 属性生效）
            WindowBackdropService.Apply(this, ConfigManager.Instance.WindowBackdrop);

            if (!startMinimized || !_windowShown)
            {
                _windowShown = true;

                await Task.Delay(30);

                Opacity = 1;
                if (RootGrid != null)
                    RootGrid.RenderTransform = TransformOperations.Parse("scale(1.0)");

                LogService.Log("程序已启动", "启动");
            }

            if (_isAutoChecking && _windowShown)
            {
                StartUpdateCheckDelayed();
            }
        };

        if (startMinimized)
        {
            StartUpdateCheckDelayed();
        }
    }

    // ============================================================
    // 全局点击音效
    // ============================================================
    private void OnGlobalPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        try
        {
            if (e.InitialPressMouseButton == MouseButton.Left)
            {
                ClickSoundService.Instance.Play();
            }
        }
        catch { }
    }

    // ============================================================
    // 延迟检查更新
    // ============================================================
    private bool _updateCheckStarted;

    private void StartUpdateCheckDelayed()
    {
        if (_updateCheckStarted) return;   // 静默启动路径 + Opened 会各调一次 → 只检查一次
        _updateCheckStarted = true;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1500);

                // ★ 上次更新是否没装成（被安全软件拦截 / 取消）：给出明确指引，不再默默失败
                try
                {
                    var attempted = UpdateService.Instance.ConsumeUpdateAttempt();
                    if (!string.IsNullOrEmpty(attempted) &&
                        Version.TryParse(attempted, out var want) &&
                        Version.TryParse(UpdateService.Instance.CurrentVersion, out var cur))
                    {
                        if (want > cur)
                        {
                            var msg = $"上次更新到 v{attempted} 未完成（安装被安全软件拦截或已取消），当前仍是 v{cur}。" +
                                      "如使用火绒等安全软件，请先把 Vael 安装目录加入信任区再重试；也可到 GitHub Releases 手动下载安装包。";
                            LogService.Log(msg, "更新");
                            await Dispatcher.UIThread.InvokeAsync(() => PushToast("更新未完成", msg, 10));
                        }
                        else
                        {
                            // ★ 更新成功（静默升级装完重启 / 手动更新完成）→ 桌面右下角淡入小提示 3 秒
                            LogService.Log($"更新完成：v{cur}（上次目标 v{attempted}）", "更新");
                            await Dispatcher.UIThread.InvokeAsync(() =>
                            {
                                try
                                {
                                    var v = UpdateService.Instance.CurrentVersion;
                                    if (Version.TryParse(v, out var vv)) v = $"{vv.Major}.{vv.Minor}.{vv.Build}";
                                    UpdateDoneToastWindow.Show(v);
                                }
                                catch { }
                            });
                        }
                    }
                }
                catch { }

                // ★ 旧版遗留的"已下载待安装"（ZIP 替换方案已废弃）：静默清理，不再弹窗
                if (UpdateService.Instance.HasPendingUpdate)
                {
                    UpdateService.Instance.CleanupPendingUpdate();
                    LogService.Log("已清理旧版遗留的待安装更新包", "更新");
                }

                // ★ 启动时检查一次，走后台自动更新流程
                var hasUpdate = await UpdateService.Instance.CheckForUpdatesAsync();
                await Dispatcher.UIThread.InvokeAsync(() => _ = HandleAutoUpdateAsync(hasUpdate));

                if (ConfigManager.Instance.AutoCheckUpdate)
                    UpdateService.Instance.StartAutoCheck();
            }
            catch (Exception ex)
            {
                LogService.Log($"自动检查更新失败: {ex.Message}", "更新");
            }
        });
    }

    public static PlaybackScheduler? Scheduler => _scheduler;

    public static void SetAutoChecking(bool value) => _isAutoChecking = value;

    public static void ApplyScheduleConfig()
    {
        if (_scheduler == null) return;
        _scheduler.Enabled = ScheduleConfig.Enabled;
        _scheduler.StartTime = ScheduleConfig.StartTime;
        _scheduler.EndTime = ScheduleConfig.EndTime;
        _scheduler.Days = ScheduleConfig.Days;
        string daysText = ScheduleConfig.Days.Count == 0
            ? "每天"
            : string.Join(",", ScheduleConfig.Days
                .OrderBy(d => (int)d == 0 ? 7 : (int)d)
                .Select(d => "周" + "日一二三四五六"[(int)d]));
        LogService.Log(
            $"调度配置同步: 启用={ScheduleConfig.Enabled}, " +
            $"时段={ScheduleConfig.StartTime:hh\\:mm}-{ScheduleConfig.EndTime:hh\\:mm}, " +
            $"星期={daysText}, " +
            $"频道={ScheduleConfig.ChannelName}",
            "调度");
    }

    // ============================================================
    // 导航
    // ============================================================
    private void NavView_SelectionChanged(object? sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (e.SelectedItem is NavigationViewItem item)
        {
            var tag = item.Tag?.ToString() ?? "";
            switch (tag)
            {
                case "features":     ContentFrame.Navigate(typeof(FeaturesView));     break;
                case "network":      ContentFrame.Navigate(typeof(NetworkView));      break;
                case "optimization": ContentFrame.Navigate(typeof(OptimizationView)); break;
                case "problems":     ContentFrame.Navigate(typeof(WindowsProblemsView)); break;
                case "backup":       ContentFrame.Navigate(typeof(BackupView));        break;
                case "widgets":      ContentFrame.Navigate(typeof(WidgetView));        break;
                case "lab":          ContentFrame.Navigate(typeof(LabView));          break;
                case "update":       ContentFrame.Navigate(typeof(UpdateView));       break;
                case "plugins":      ContentFrame.Navigate(typeof(PluginsView));      break;
                case "settings":
                    ContentFrame.Navigate(typeof(SettingsView));
                    break;
                case "about":        ContentFrame.Navigate(typeof(AboutView));         break;
                default:
                    // ★ 插件注册的选项卡：tag = plugin:{id}
                    if (tag.StartsWith("plugin:", StringComparison.Ordinal) &&
                        _pluginPages.TryGetValue(tag, out var page))
                        ContentFrame.Content = page(); // 插件页实例直接承载
                    break;
            }
            UpdateBackButtonState();
        }
    }

    private void UpdateBackButtonState()
    {
        try
        {
            var isRoot = ContentFrame.Content is null or FeaturesView;
            NavView.IsBackEnabled = !isRoot;
            // 首页不显示返回箭头（Fluent 惯例：根页没有"返回"可回）
            NavView.IsBackButtonVisible = !isRoot;
        }
        catch { }
    }

    // ============================================================
    // ★ 全局多语：语言切换后重建当前页并刷新全窗文本
    // ============================================================
    private void OnLanguageChanged()
    {
        Dispatcher.UIThread.Post(RelocalizeAll, DispatcherPriority.Background);
    }

    private void RelocalizeAll()
    {
        try
        {
            // 动态生成内容的页面（小组件画廊 / 常见问题 / 设置 ...）重建一次，让新语言生效
            if (ContentFrame.Content is Control cur && cur.GetType().Namespace == "SBtools.Views")
            {
                try { ContentFrame.Navigate(cur.GetType()); } catch { }
            }
            LocalizationService.ApplyTo(this);
            Dispatcher.UIThread.Post(() => LocalizationService.ApplyTo(this), DispatcherPriority.Loaded);
        }
        catch (Exception ex) { LogService.Log($"切换语言刷新失败: {ex.Message}", "多语"); }
    }

    // ============================================================
    // 插件选项卡注册
    // ============================================================
    private static readonly Dictionary<string, Func<Avalonia.Controls.Control>> _pluginPages = new();

    /// <summary>插件注册侧边栏选项卡（追加到导航末尾）</summary>
    public static void RegisterPluginTab(string pluginId, string title, Func<Avalonia.Controls.Control> buildPage)
    {
        var tag = "plugin:" + pluginId;
        _pluginPages[tag] = buildPage;
        var inst = _instance;
        if (inst == null) return;
        // ★ 去重：同 tag 已存在导航项就不再加（防止重复加载叠出两个页签）
        if (inst.NavView.MenuItems.OfType<NavigationViewItem>().Any(i => i.Tag?.ToString() == tag))
            return;
        var item = new NavigationViewItem { Content = title, Tag = tag };
        inst.NavView.MenuItems.Add(item);
    }

    /// <summary>移除插件选项卡</summary>
    public static void RemovePluginTab(string pluginId)
    {
        var tag = "plugin:" + pluginId;
        _pluginPages.Remove(tag);
        var inst = _instance;
        if (inst == null) return;
        var item = inst.NavView.MenuItems.OfType<NavigationViewItem>()
            .FirstOrDefault(i => i.Tag?.ToString() == tag);
        if (item != null) inst.NavView.MenuItems.Remove(item);
    }

    /// <summary>全局页面进入动画：与「关于」页同款的逐块浮入（About / Settings 自带入场，跳过以免叠加）</summary>
    private void AnimateContentIn()
    {
        try
        {
            if (ContentFrame.Content is not Control c) return;
            if (c is AboutView or SettingsView) return;
            PageIntro.Play(c);
        }
        catch { }
    }

    /// <summary>供其它页面跳转到指定导航页（tag 与 MainWindow.axaml 菜单 Tag 一致）。</summary>
    public static void NavigateTo(string tag)
    {
        if (_instance == null) return;
        var item = _instance.NavView.MenuItems
            .OfType<NavigationViewItem>()
            .FirstOrDefault(i => i.Tag?.ToString() == tag);
        if (item != null)
            _instance.NavView.SelectedItem = item;
    }

    // ============================================================
    // 平台能力：按平台隐藏不可用的导航项
    // ============================================================
    private void ApplyPlatformAvailability()
    {
        if (PlatformInfo.IsWindows) return;

        HideNavItem("optimization");
        HideNavItem("problems");
    }

    private void HideNavItem(string tag)
    {
        var item = NavView.MenuItems
            .OfType<NavigationViewItem>()
            .FirstOrDefault(i => i.Tag?.ToString() == tag);
        if (item != null)
            NavView.MenuItems.Remove(item);
    }

    // ============================================================
    // 导航返回（NavigationView 自带返回按钮）
    // ============================================================
    private void NavView_BackRequested(object? sender, NavigationViewBackRequestedEventArgs e)
    {
        try
        {
            LogService.Log("点击返回按钮", "导航");

            // 1) 同步侧边栏选中项（由 SelectionChanged 触发导航）
            var featuresItem = NavView.MenuItems
                .OfType<NavigationViewItem>()
                .FirstOrDefault(i => i.Tag?.ToString() == "features");
            if (featuresItem != null)
                NavView.SelectedItem = featuresItem;

            // 2) 兜底：若内容还不是主页，直接强制导航（不依赖 SelectedItem 事件）
            if (ContentFrame.Content is not FeaturesView)
                ContentFrame.Navigate(typeof(FeaturesView));
        }
        catch (Exception ex)
        {
            LogService.Log($"返回失败: {ex.Message}", "导航");
        }
    }

    // ============================================================
    // 网络监控
    // ============================================================
    private void InitNetworkMonitor()
    {
        try
        {
            NetworkMonitor.Instance.Start(15);

            NetworkMonitor.Instance.StatusChanged += (connected) =>
            {
                LogService.Log(
                    $"网络状态变化: {(connected ? "已连接" : "断开")}",
                    "网络");
            };

            LogService.Log("全局网络监控已启动", "网络");
        }
        catch (Exception ex)
        {
            LogService.Log($"网络监控启动失败: {ex.Message}", "网络");
        }
    }

    public static void RefreshAuthenticator()
    {
        try
        {
            NetworkMonitor.Instance.ReloadCredentials();
            LogService.Log("认证凭据已刷新", "网络");
        }
        catch { }
    }

    // ============================================================
    // 自动更新
    // ============================================================
    private void InitUpdateService()
    {
        try
        {
            var updater = UpdateService.Instance;

            // ★ 后台自动更新（定时检查）：发现新版本后按设置决定是否静默下载/安装
            updater.AutoCheckCompleted += hasUpdate =>
            {
                Dispatcher.UIThread.Post(() => _ = HandleAutoUpdateAsync(hasUpdate));
            };

            updater.InstallCompleted += success =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (success)
                        PushToast("更新安装已开始", "应用即将自动重启。");
                    else
                        PushToast("更新失败", UpdateService.Instance.LastError ?? "请稍后重试。");
                });
            };

            // ★ 主界面最底端更新进度条：自动 / 手动 / 强制更新都走这些事件
            updater.DownloadStarted += () => Dispatcher.UIThread.Post(() =>
            {
                _updateBarState = 0; _updatePercent = 0; _updateSpeed = ""; _updateBarHideTimer?.Stop();
                RenderUpdateBar();
                UpdateProgressHost.IsVisible = true;
                if (WatermarkBadge != null) WatermarkBadge.IsVisible = false;
            });
            updater.DownloadProgressChanged += p => Dispatcher.UIThread.Post(() => ShowUpdateBar(p));
            updater.DownloadSpeedChanged += speed => Dispatcher.UIThread.Post(() => SetUpdateBarSpeed(speed));
            updater.DownloadCompleted += ok => Dispatcher.UIThread.Post(() => OnUpdateDownloadCompleted(ok));

            LogService.Log("更新事件已订阅", "更新");
        }
        catch (Exception ex)
        {
            LogService.Log($"订阅更新事件失败: {ex.Message}", "更新");
        }
    }

    // ============================================================
    // ★ 主界面最底端更新进度条（蓝条 + 右侧小字状态）
    // ============================================================
    private int _updatePercent;
    private string _updateSpeed = "";
    private int _updateBarState;            // 0=下载中 1=下载完成 2=失败
    private DispatcherTimer? _updateBarHideTimer;

    private void ShowUpdateBar(int percent)
    {
        try
        {
            if (UpdateProgressHost == null) return;
            if (_updateBarState != 0) { _updateBarState = 0; _updateSpeed = ""; }
            _updatePercent = Math.Clamp(percent, 0, 100);
            UpdateProgressBar.Value = _updatePercent;
            UpdateProgressHost.IsVisible = true;
            if (WatermarkBadge != null) WatermarkBadge.IsVisible = false;
            if (_updatePercent >= 100) _updateBarState = 1;
            RenderUpdateBar();
        }
        catch { }
    }

    private void SetUpdateBarSpeed(string speed)
    {
        try
        {
            _updateSpeed = speed == "完成" ? "" : speed;
            if (UpdateProgressHost?.IsVisible == true && _updateBarState == 0) RenderUpdateBar();
        }
        catch { }
    }

    private void RenderUpdateBar()
    {
        try
        {
            if (UpdateProgressText == null) return;
            bool en = LocalizationService.IsEnglish;
            if (_updateBarState == 2)
            {
                UpdateProgressText.Text = en ? "Update failed — see the Update page" : "更新失败 — 详见「更新」页";
                return;
            }
            if (_updateBarState == 1)
            {
                UpdateProgressBar.Value = 100;
                var v = UpdateService.Instance.LatestVersion;
                UpdateProgressText.Text = en
                    ? (string.IsNullOrEmpty(v) ? "Downloaded · starting installer…" : $"Downloaded v{v} · starting installer…")
                    : (string.IsNullOrEmpty(v) ? "下载完成 · 正在启动安装程序…" : $"下载完成 v{v} · 正在启动安装程序…");
                return;
            }
            var pct = _updatePercent > 0 ? $"{_updatePercent}%" : (en ? "preparing…" : "准备中…");
            var ver = UpdateService.Instance.LatestVersion;
            UpdateProgressText.Text = (en ? "Downloading update " : "正在下载更新 ") + pct
                + (string.IsNullOrEmpty(_updateSpeed) ? "" : " · " + _updateSpeed)
                + (string.IsNullOrEmpty(ver) ? "" : $"  (v{ver})");
        }
        catch { }
    }

    private void OnUpdateDownloadCompleted(bool ok)
    {
        try
        {
            if (UpdateProgressHost?.IsVisible != true) return;
            _updateBarState = ok ? 1 : 2;
            if (ok) _updatePercent = 100;
            RenderUpdateBar();
            _updateBarHideTimer?.Stop();
            if (!ok)
            {
                _updateBarHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                _updateBarHideTimer.Tick += (_, _) => { _updateBarHideTimer?.Stop(); HideUpdateBar(); };
                _updateBarHideTimer.Start();
            }
        }
        catch { }
    }

    private void HideUpdateBar()
    {
        try
        {
            UpdateProgressHost.IsVisible = false;
            if (WatermarkBadge != null) WatermarkBadge.IsVisible = true;
            _updateBarState = 0; _updatePercent = 0; _updateSpeed = "";
            UpdateProgressBar.Value = 0;
        }
        catch { }
    }

    // ============================================================
    // ★ 后台自动更新流程（与手动「检查更新」分开）
    // ============================================================
    /// <summary>
    /// 安装（更新）前的杀毒软件提醒：火绒会误报并隔离 SBtools.dll → 安装回滚。
    /// 仅在主窗口可见时弹出；隐藏/托盘运行时返回 true 保持全后台（不打扰）。
    /// 返回 false = 用户取消本次更新。
    /// </summary>
    public static async Task<bool> ConfirmInstallBeforeUpdateAsync()
    {
        try
        {
            if (_instance == null || _instance._isHiddenToTray || !_instance.IsVisible) return true;
            var dlg = new UpdateWarningDialog();
            return await dlg.ShowDialog<bool>(_instance);
        }
        catch (Exception ex)
        {
            LogService.Log($"安装前提示异常: {ex.Message}", "更新");
            return true;
        }
    }

    private async Task HandleAutoUpdateAsync(bool hasUpdate)
    {
        if (!hasUpdate) return;
        if (_updateInProgress) return;
        _updateInProgress = true;

        try
        {
            var version = UpdateService.Instance.LatestVersion ?? "";
            bool autoDownload = ConfigManager.Instance.AutoDownloadUpdate;
            bool autoInstall  = ConfigManager.Instance.AutoInstallUpdate;
            bool hidden = _isHiddenToTray || !IsVisible;

            // ★ 隐藏运行（托盘/开机自启）时一律全后台：不弹确认框、不拉起主窗口
            if (!autoDownload && !hidden)
            {
                // 下载方式=手动且窗口可见：弹窗确认是否下载
                if (_isHiddenToTray || !IsVisible) RestoreMainWindow();
                var dialog = new UpdateAvailableDialog(version, UpdateService.Instance.GetChangelog());
                if (!await dialog.ShowDialog<bool>(this))
                {
                    LogService.Log($"用户忽略新版本 {version}", "更新");
                    return;
                }
            }
            else
            {
                PushToast("发现新版本", hidden ? $"后台自动更新 v{version} …" : $"正在自动下载 v{version} …");
            }

            bool fullyAuto = hidden || (autoDownload && autoInstall);

            // ★ 安装前先提醒关闭杀毒软件（仅窗口可见时弹；托盘/开机自启的后台更新保持全后台）
            if (!hidden && !await ConfirmInstallBeforeUpdateAsync())
            {
                LogService.Log("用户取消了更新（安装前未确认关闭杀毒软件）", "更新");
                return;
            }

            var progress = fullyAuto ? null : new UpdateDownloadDialog();
            if (progress != null) progress.Show(this);

            // ★ 全后台自动更新：/VERYSILENT 无任何窗口；装完按原启动模式重启（静默启动不弹窗）
            bool downloaded = await UpdateService.Instance.DownloadAsync(silentInstall: fullyAuto);
            if (progress != null) { try { await progress.CloseWithAnimationAsync(); } catch { } }

            if (!downloaded)
            {
                PushToast("更新失败", UpdateService.Instance.LastError ?? "下载失败，请稍后重试。");
                return;
            }

            // Windows：安装器已在前台跑起来了，进程马上退出（DownloadAsync 内部 Environment.Exit）
            if (OperatingSystem.IsWindows()) return;

            if (autoInstall || hidden)
            {
                // 隐藏运行/自动安装：直接装（带右下角进度）
                await InstallWithProgressAsync();
            }
            else
            {
                // 安装方式=手动：弹窗确认
                if (_isHiddenToTray || !IsVisible) RestoreMainWindow();
                var dialog = new UpdateAvailableDialog(version, "新版本已下载完成，是否立即安装？", "安装更新", "立即安装");
                if (await dialog.ShowDialog<bool>(this))
                    await InstallWithProgressAsync();
                else
                    PushToast("更新已下载", "稍后会再次提示安装。");
            }
        }
        catch (Exception ex)
        {
            LogService.Log($"自动更新流程异常: {ex.Message}", "更新");
        }
        finally
        {
            _updateInProgress = false;
        }
    }

    /// <summary>
    /// 当前是否处于后台运行（已隐藏到托盘 / 静默启动还没显示过主窗口）。
    /// ★ 静默更新重启后要保持后台：UpdateService.WriteRelaunchArgs 会据此记下 --background。
    /// </summary>
    public static bool IsBackground => _instance is not null && (_instance._isHiddenToTray || !_instance.IsVisible);

    // ============================================================
    // 隐藏 / 恢复
    // ============================================================
    private void HideToTray()
    {
        try
        {
            _isHiddenToTray = true;
            Hide();
            ShowInTaskbar = false;
            LogService.Log("窗口已隐藏到托盘", "窗口");
        }
        catch { }
    }

    private void RestoreMainWindow()
    {
        try
        {
            LogService.Log($"恢复窗口：IsVisible={IsVisible}, _windowShown={_windowShown}", "窗口");

            _isHiddenToTray = false;

            Opacity = 1;
            if (RootGrid != null)
                RootGrid.RenderTransform = TransformOperations.Parse("scale(1.0)");

            ShowInTaskbar = true;
            WindowState = WindowState.Normal;

            if (!IsVisible)
            {
                Show();
            }

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    Activate();
                    Topmost = true;
                    Topmost = false;
                }
                catch { }
            }, DispatcherPriority.Background);

            LogService.Log("窗口已恢复", "窗口");
        }
        catch (Exception ex)
        {
            LogService.Log($"恢复窗口失败: {ex.Message}", "窗口");
        }
    }

    // ============================================================
    // 关闭
    // ============================================================
    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_reallyQuit) return;

        if (_isHiddenToTray)
        {
            LogService.Log("内部隐藏导致的 Closing，放行", "窗口");
            return;
        }

        if (_closingDialogShown) { e.Cancel = true; return; }

        if (ConfigManager.Instance.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        e.Cancel = true;
        _closingDialogShown = true;

        try
        {
            Opacity = 1;

            if (!IsVisible)
            {
                RestoreMainWindow();
                await Task.Delay(150);
            }

            var dialog = new CloseConfirmDialog();
            var result = await dialog.ShowDialog<CloseAction>(this);

            switch (result)
            {
                case CloseAction.Quit:
                    _reallyQuit = true;
                    QuitApplication();
                    break;
                case CloseAction.MinimizeToTray:
                    HideToTray();
                    PushToast("已最小化", "Vael正在后台运行，双击托盘图标可恢复。");
                    break;
            }
        }
        catch (Exception ex)
        {
            LogService.Log($"关闭询问异常: {ex.Message}", "窗口");
        }
        finally { _closingDialogShown = false; }
    }

    // ============================================================
    // ★ 从托盘触发退出（带安全码验证）
    // ============================================================
    private async Task TryQuitFromTrayAsync()
    {
        try
        {
            bool needPassword = false;
            try
            {
                needPassword = ConfigManager.Instance.QuitPasswordEnabled
                    && !string.IsNullOrEmpty(ConfigManager.Instance.QuitPassword);
            }
            catch { }

            if (!needPassword)
            {
                _reallyQuit = true;
                QuitApplication();
                return;
            }

            if (_isHiddenToTray || !IsVisible)
                RestoreMainWindow();

            await Task.Delay(100);

            var dialog = new QuitPasswordDialog();
            await dialog.ShowDialog(this);

            if (!dialog.Verified)
            {
                LogService.Log("托盘退出被取消（安全码验证失败或未通过）", "托盘");
                return;
            }

            LogService.Log("托盘退出验证通过，开始退出", "托盘");
            _reallyQuit = true;
            QuitApplication();
        }
        catch (Exception ex)
        {
            LogService.Log($"托盘退出异常: {ex.Message}", "托盘");
        }
    }

    // ============================================================
    // 退出
    // ============================================================
    private void QuitApplication()
    {
        try
        {
            LogService.Log("准备退出程序", "退出");

            ClosePlayerWindow();

            try { NetworkMonitor.Instance.Stop(); } catch { }

            _scheduler?.Dispose();
            _scheduler = null;

            try { UpdateService.Instance.StopAutoCheck(); } catch { }
            try { LocalIpcServer.Instance.Stop(); } catch { }
            try { ClickSoundService.Instance.Dispose(); } catch { }

            if (_trayIcon != null)
            {
                _trayIcon.IsVisible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                lifetime.Shutdown();
        }
        catch { Environment.Exit(0); }
    }

    // ============================================================
    // 调度器
    // ============================================================
    private void OnScheduleStart()
        => StartPlayer(ScheduleConfig.ChannelName, "定时播放", "调度");

    /// <summary>托盘「测试播放」：恢复上次观看的频道</summary>
    private void TestPlayLastChannel()
        => StartPlayer(ConfigManager.Instance.LastChannelName, "测试播放", "播放");

    /// <summary>供其它页面调用的「播放 CCTV」入口（恢复上次频道）</summary>
    public static void PlayCctv() => _instance?.TestPlayLastChannel();

    /// <summary>功能页卡片入口：进入梗图合集（侧边栏无该项 → 清空选中态）</summary>
    public static void ShowGallery()
    {
        if (_instance == null) return;
        _instance.NavView.SelectedItem = null;
        _instance.ContentFrame.Navigate(typeof(GalleryView));
    }

    /// <summary>功能页卡片入口：进入小组件页（走侧栏「小组件」选中项，选中态自动同步）</summary>
    public static void ShowWidgetPage()
    {
        NavigateTo("widgets");
    }

    /// <summary>功能页卡片入口：Windows 11 绕过配置要求升级（侧边栏无该项 → 清空选中态；返回箭头回功能页）</summary>
    public static void ShowWin11Page()
    {
        if (_instance == null) return;
        _instance.NavView.SelectedItem = null;
        _instance.ContentFrame.Navigate(typeof(Win11View));
    }

    private void StartPlayer(string channelName, string toastTitle, string logSource)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                ClosePlayerWindow();

                if (!PlatformInfo.CanUseCctv)
                {
                    PushToast(toastTitle, "CCTV 直播仅支持 Windows（依赖 WebView2）");
                    return;
                }

                var name = CctvChannels.Resolve(channelName);
                var url = CctvWebPlayerWindow.GetCctvLiveUrl(name)
                          ?? "https://tv.cctv.com/live/cctv13/";

                LogService.Log($"{toastTitle}: {name}", logSource);
                await Task.Delay(150);

                _playerWindow = new CctvWebPlayerWindow(url);
                _playerWindow.Closed += (_, _) =>
                {
                    LogService.Log("播放窗口已关闭", "播放");
                    _playerWindow = null;
                };
                _playerWindow.Show();

                PushToast(toastTitle, $"正在播放 {name}");
            }
            catch (Exception ex)
            {
                LogService.Log($"{toastTitle}异常: {ex.Message}", logSource);
            }
        });
    }

    private void OnScheduleStop()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                LogService.Log("定时结束，关闭播放窗口", "调度");
                ClosePlayerWindow();
                PushToast("定时播放", "播放时段结束，已关闭");
            }
            catch { }
        });
    }

    private void ClosePlayerWindow()
    {
        try
        {
            if (_playerWindow != null)
            {
                _playerWindow.Close();
                _playerWindow = null;
            }
        }
        catch { }
    }

    // ============================================================
    // 托盘
    // ============================================================
    private void SetupTrayIcon()
    {
        try
        {
            var icon = new WindowIcon(AssetLoader.Open(new Uri("avares://SBtools/Assets/app.ico")));

            _trayIcon = new TrayIcon
            {
                Icon = icon,
                ToolTipText = "Vael",
                IsVisible = true
            };

            _trayIcon.Clicked += (_, _) =>
            {
                Dispatcher.UIThread.Post(() => RestoreMainWindow(), DispatcherPriority.Background);
            };

            var menu = new NativeMenu();

            var showItem = new NativeMenuItem("显示主窗口");
            showItem.Click += (_, _) =>
            {
                Dispatcher.UIThread.Post(() => RestoreMainWindow(), DispatcherPriority.Background);
            };
            menu.Add(showItem);
            menu.Add(new NativeMenuItemSeparator());

            var connectItem = new NativeMenuItem("立即连接");
            connectItem.Click += async (_, _) =>
            {
                try
                {
                    var ok = await NetworkMonitor.Instance.ForceAuthenticateAsync();
                    PushToast(ok ? "认证成功" : "认证失败",
                              ok ? "校园网已连接" : "请检查账号密码或网络");
                }
                catch (Exception ex)
                {
                    PushToast("认证异常", ex.Message);
                }
            };
            menu.Add(connectItem);

            var testPlayItem = new NativeMenuItem("测试播放频道");
            testPlayItem.Click += (_, _) => TestPlayLastChannel();
            menu.Add(testPlayItem);

            var stopPlayItem = new NativeMenuItem("关闭播放");
            stopPlayItem.Click += (_, _) => OnScheduleStop();
            menu.Add(stopPlayItem);
            menu.Add(new NativeMenuItemSeparator());

            // ★ 退出菜单项：走安全码验证
            var quitItem = new NativeMenuItem("退出");
            quitItem.Click += (_, _) =>
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    await TryQuitFromTrayAsync();
                }, DispatcherPriority.Background);
            };
            menu.Add(quitItem);

            _trayIcon.Menu = menu;
            LogService.Log("托盘图标已创建", "托盘");
        }
        catch (Exception ex)
        {
            LogService.Log($"托盘创建失败: {ex.Message}", "托盘");
        }
    }

    // ============================================================
    // 通知
    // ============================================================
    public static void PushToast(string title, string message, int durationSeconds = 5)
    {
        if (_instance == null) return;

        void Dispatch()
        {
            try
            {
                var window = _instance;
                if (window == null) return;

                if (window.IsVisible && !window._isHiddenToTray)
                {
                    var host = window.FindControl<ToastHost>("GlobalToastHost");
                    if (host != null)
                    {
                        var toast = new NotificationToast { Title = title, Message = message };
                        toast.Closed += (_, _) => { try { host.Children.Remove(toast); } catch { } };
                        host.Children.Add(toast);
                        _ = SafeShowAsync(toast, durationSeconds);
                        return;
                    }
                }

                ShowStandaloneToast(title, message, durationSeconds);
            }
            catch { }
        }

        if (Dispatcher.UIThread.CheckAccess())
            Dispatch();
        else
            Dispatcher.UIThread.Post(Dispatch);
    }

    // ============================================================
    // 更新安装进度（右下角小弹窗 + 进度条）
    // ============================================================
    private static NotificationToast? _updateProgressToast;

    /// <summary>在右下角显示一个常驻的更新进度弹窗。</summary>
    public static void PushUpdateProgress(string title, string message)
    {
        if (_instance == null) return;

        void Dispatch()
        {
            try
            {
                var window = _instance;
                if (window == null) return;

                var host = window.FindControl<ToastHost>("GlobalToastHost");
                if (host == null) return;

                try { _updateProgressToast?.HideAsync(); } catch { }
                _updateProgressToast = null;

                var toast = new NotificationToast { Title = title, Message = message };
                toast.SetProgress(0);
                toast.Closed += (_, _) => { try { host.Children.Remove(toast); } catch { } };
                host.Children.Add(toast);
                _ = toast.ShowPersistentAsync();
                _updateProgressToast = toast;
            }
            catch { }
        }

        if (Dispatcher.UIThread.CheckAccess())
            Dispatch();
        else
            Dispatcher.UIThread.Post(Dispatch);
    }

    /// <summary>更新进度（0~1），可选更新副标题。</summary>
    public static void SetUpdateProgress(double percent, string? message = null)
    {
        if (_instance == null) return;

        void Dispatch()
        {
            try
            {
                _updateProgressToast?.SetProgress(percent);
                if (message != null && _updateProgressToast != null)
                    _updateProgressToast.Message = message;
            }
            catch { }
        }

        if (Dispatcher.UIThread.CheckAccess())
            Dispatch();
        else
            Dispatcher.UIThread.Post(Dispatch);
    }

    public static void CloseUpdateProgress()
    {
        if (_instance == null) return;

        void Dispatch()
        {
            try
            {
                _updateProgressToast?.HideAsync();
                _updateProgressToast = null;
            }
            catch { }
        }

        if (Dispatcher.UIThread.CheckAccess())
            Dispatch();
        else
            Dispatcher.UIThread.Post(Dispatch);
    }

    /// <summary>带右下角进度弹窗的安装。</summary>
    public static async Task InstallWithProgressAsync()
    {
        PushUpdateProgress("正在安装更新", "准备中…");
        SetUpdateProgress(0.05, "检查更新包…");

        var progress = new Progress<double>(p =>
        {
            SetUpdateProgress(p, p switch
            {
                < 0.30 => "检查更新包…",
                < 0.60 => "生成替换脚本…",
                < 0.90 => "启动更新程序…",
                _ => "即将重启…",
            });
        });

        try
        {
            var ok = await UpdateService.Instance.InstallAsync(progress);
            if (!ok)
            {
                // ★ 旧 bug：InstallAsync 返回 false（如 Windows 无 pending 更新）时
                //   进度遮罩永远不关，界面卡死在"正在安装更新"
                CloseUpdateProgress();
                PushToast("更新", UpdateService.Instance.LastError ?? "没有可安装的更新");
            }
        }
        catch
        {
            CloseUpdateProgress();
            throw;
        }
    }

    private static async Task SafeShowAsync(NotificationToast toast, int durationSeconds)
    {
        try { await toast.ShowAsync(durationSeconds); }
        catch (OperationCanceledException) { }
        catch { }
    }

    private static void ShowStandaloneToast(string title, string message, int durationSeconds)
    {
        try
        {
            var toast = new NotificationToast { Title = title, Message = message };

            var win = new Window
            {
                SystemDecorations = SystemDecorations.None,
                Background = Brushes.Transparent,
                TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
                CanResize = false,
                ShowInTaskbar = false,
                SizeToContent = SizeToContent.WidthAndHeight,
                Topmost = true,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Content = toast
            };

            win.Opened += (_, _) =>
            {
                var screen = win.Screens.ScreenFromWindow(win) ?? win.Screens.Primary;
                if (screen != null)
                {
                    var area = screen.WorkingArea;
                    int w = 380;
                    win.Position = new PixelPoint(area.Right - w - 24, area.Y + 20);
                }
            };

            toast.Closed += (_, _) => { try { win.Close(); } catch { } };
            win.Show();
            _ = SafeShowAsync(toast, durationSeconds);
        }
        catch { }
    }

    // ============================================================
    // 清理
    // ============================================================
    protected override void OnClosed(EventArgs e)
    {
        try
        {
            ClosePlayerWindow();

            try { NetworkMonitor.Instance.Stop(); } catch { }

            if (_trayIcon != null)
            {
                _trayIcon.IsVisible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }
        catch { }

        _scheduler?.Dispose();
        _scheduler = null;
        _instance = null;

        base.OnClosed(e);
    }
}