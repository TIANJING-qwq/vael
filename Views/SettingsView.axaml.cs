using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using SBtools.Controls;
using SBtools.Models;
using SBtools.Services;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SBtools.Views;

public partial class SettingsView : UserControl
{
    private readonly ConfigManager _config = ConfigManager.Instance;
    private bool _isInitializing;

    /// <summary>本次进入设置页是否已通过安全码验证</summary>
    private bool _isUnlocked;

    /// <summary>本次锁定是否已记录日志（避免重复进入时刷屏）</summary>
    private bool _lockLogged;

    public SettingsView()
    {
        InitializeComponent();
        _isInitializing = true;

        // ★ 界面语言（全局多语）
        var langCombo = this.FindControl<ComboBox>("LanguageComboBox");
        if (langCombo != null)
            langCombo.SelectedIndex = LocalizationService.IsEnglish ? 1 : 0;

        // WiFi 认证
        var usernameBox = this.FindControl<TextBox>("UsernameBox");
        var passwordBox = this.FindControl<TextBox>("PasswordBox");
        if (usernameBox != null) usernameBox.Text = _config.Username;
        if (passwordBox != null) passwordBox.Text = _config.Password;

        // 主题
        var themeCombo = this.FindControl<ComboBox>("ThemeModeComboBox");
        if (themeCombo != null)
        {
            themeCombo.SelectedIndex = _config.ThemeMode switch
            {
                "Light" => 0,
                "Dark"  => 1,
                _       => 2,
            };
        }

        // 窗口材质
        var backdropCombo = this.FindControl<ComboBox>("WindowBackdropComboBox");
        if (backdropCombo != null)
        {
            backdropCombo.SelectedIndex = _config.WindowBackdrop switch
            {
                "Mica"    => 0,
                "Acrylic" => 1,
                _         => 2,
            };
        }

        // 点击音效
        var clickSoundSwitch = this.FindControl<ToggleSwitch>("ClickSoundSwitch");
        if (clickSoundSwitch != null)
            clickSoundSwitch.IsChecked = _config.ClickSoundEnabled;

        var clickSoundSlider = this.FindControl<Slider>("ClickSoundVolumeSlider");
        if (clickSoundSlider != null)
            clickSoundSlider.Value = _config.ClickSoundVolume;

        var clickSoundText = this.FindControl<TextBlock>("ClickSoundVolumeText");
        if (clickSoundText != null)
            clickSoundText.Text = _config.ClickSoundVolume.ToString();

        LoadSoundFiles();

        // 更新代理
        var proxyCombo = this.FindControl<ComboBox>("UpdateProxyComboBox");
        if (proxyCombo != null)
        {
            proxyCombo.SelectedIndex = _config.UpdateProxy switch
            {
                "https://gh-proxy.com/"    => 1,
                "https://gh-proxy.org/"    => 2,
                "https://v4.gh-proxy.org/" => 3,
                "https://v6.gh-proxy.org/" => 4,
                _ => 0,
            };
        }

        // ★ 自动检测最佳线路
        var autoLineSwitch = this.FindControl<ToggleSwitch>("UpdateProxyAutoSwitch");
        if (autoLineSwitch != null) autoLineSwitch.IsChecked = _config.UpdateProxyAuto;
        UpdateBestLineHint();

        // 更新：下载方式 / 安装方式
        var autoDlSwitch = this.FindControl<ToggleSwitch>("AutoDownloadSwitch");
        if (autoDlSwitch != null)
            autoDlSwitch.IsChecked = _config.AutoDownloadUpdate;

        var autoInSwitch = this.FindControl<ToggleSwitch>("AutoInstallSwitch");
        if (autoInSwitch != null)
            autoInSwitch.IsChecked = _config.AutoInstallUpdate;

        // 图库位置
        UpdateGalleryPathDisplay();

        // 通知
        var autoCollapseSwitch = this.FindControl<ToggleSwitch>("AutoCollapseSwitch");
        if (autoCollapseSwitch != null)
            autoCollapseSwitch.IsChecked = _config.AutoCollapseOnNewToast;
        ToastHost.AutoCollapseOnNew = _config.AutoCollapseOnNewToast;

        // 插件联动
        var autoActionSwitch = this.FindControl<ToggleSwitch>("AutoActionSwitch");
        if (autoActionSwitch != null)
            autoActionSwitch.IsChecked = _config.AutoActionOnNotify;

        // ★ 插件联动：联动音频文件（Sounds 目录）
        var actionAudio = this.FindControl<ComboBox>("AutoActionAudioComboBox");
        if (actionAudio != null)
        {
            var sounds = ClickSoundService.GetAvailableSounds();
            actionAudio.ItemsSource = sounds;
            var cur = _config.AutoActionAudio;
            var ai = Array.IndexOf(sounds, cur);
            if (ai < 0 && sounds.Length > 0) ai = 0;
            actionAudio.SelectedIndex = ai;
            if (ai >= 0 && string.IsNullOrEmpty(cur)) _config.AutoActionAudio = sounds[ai];
        }

        var urlBox = this.FindControl<TextBox>("AutoActionUrlBox");
        if (urlBox != null) urlBox.Text = _config.AutoActionUrl;

        var countBox = this.FindControl<NumericUpDown>("AutoActionCountBox");
        if (countBox != null) countBox.Value = _config.AutoActionOpenCount;

        var intervalBox = this.FindControl<NumericUpDown>("AutoActionIntervalBox");
        if (intervalBox != null) intervalBox.Value = _config.AutoActionOpenIntervalMs;

        var volumeBox = this.FindControl<NumericUpDown>("AutoActionVolumeBox");
        if (volumeBox != null) volumeBox.Value = _config.AutoActionVolume;

        var holdBox = this.FindControl<NumericUpDown>("AutoActionHoldBox");
        if (holdBox != null) holdBox.Value = _config.AutoActionVolumeHoldSeconds;

        var overlaySwitch = this.FindControl<ToggleSwitch>("OverlaySwitch");
        if (overlaySwitch != null)
            overlaySwitch.IsChecked = _config.AutoActionShowOverlay;

        var overlaySecBox = this.FindControl<NumericUpDown>("OverlaySecondsBox");
        if (overlaySecBox != null) overlaySecBox.Value = _config.AutoActionOverlaySeconds;

        // 密码确认框
        var passwordPromptSwitch = this.FindControl<ToggleSwitch>("PasswordPromptSwitch");
        if (passwordPromptSwitch != null)
            passwordPromptSwitch.IsChecked = _config.PasswordPromptEnabled;

        var passwordPromptSecBox = this.FindControl<NumericUpDown>("PasswordPromptSecondsBox");
        if (passwordPromptSecBox != null)
            passwordPromptSecBox.Value = _config.PasswordPromptSeconds;

        var passwordPromptPwdBox = this.FindControl<TextBox>("PasswordPromptPasswordBox");
        if (passwordPromptPwdBox != null)
            passwordPromptPwdBox.Text = _config.PasswordPromptPassword;

        // 程序选项
        var autoStartSwitch = this.FindControl<ToggleSwitch>("AutoStartSwitch");
        var autoStartMinimizedSwitch = this.FindControl<ToggleSwitch>("AutoStartMinimizedSwitch");
        var minTraySwitch = this.FindControl<ToggleSwitch>("MinTraySwitch");

        if (autoStartSwitch != null)
            autoStartSwitch.IsChecked = _config.AutoStartOnBoot;
        if (autoStartMinimizedSwitch != null)
            autoStartMinimizedSwitch.IsChecked = _config.AutoStartMinimized;
        if (minTraySwitch != null)
            minTraySwitch.IsChecked = _config.MinimizeToTrayOnClose;

        var startupAnimSwitch = this.FindControl<ToggleSwitch>("StartupAnimationSwitch");
        if (startupAnimSwitch != null)
            startupAnimSwitch.IsChecked = _config.StartupAnimationEnabled;

        // ★ 退出安全码
        var quitPwdSwitch = this.FindControl<ToggleSwitch>("QuitPasswordSwitch");
        if (quitPwdSwitch != null)
        {
            // 旧配置可能"已启用 + 空码"（旧 bug 造成）：清掉这个无效状态
            string code;
            try { code = _config.QuitPassword; } catch { code = ""; }
            if (_config.QuitPasswordEnabled && string.IsNullOrEmpty(code))
                _config.QuitPasswordEnabled = false;
            quitPwdSwitch.IsChecked = _config.QuitPasswordEnabled;
        }

        var quitPwdBox = this.FindControl<TextBox>("QuitPasswordBox");
        if (quitPwdBox != null)
        {
            try { quitPwdBox.Text = _config.QuitPassword; } catch { }
        }

        // ★ 更改设置需要安全码
        var protectSwitch = this.FindControl<ToggleSwitch>("ProtectSettingsSwitch");
        if (protectSwitch != null)
            protectSwitch.IsChecked = _config.ProtectSettingsEnabled;

        // ★ 限制浏览器访问网页
        var blockSwitch = this.FindControl<ToggleSwitch>("BrowserBlockSwitch");
        if (blockSwitch != null) blockSwitch.IsChecked = _config.BrowserBlockEnabled;
        UpdateBrowserBlockStatus();

        _isInitializing = false;

        // ★ 入场初始态（与关于页同一套浮入）：页头 → 标签区 → 当前分类内容逐行
        PrepIn(HeaderPanel, 8);
        PrepIn(SettingsTabs, 14);

        // ★ 每次进入结构树（即进入设置页）都重新上锁
        AttachedToVisualTree += (_, _) => OnEnter();
        AttachedToVisualTree += async (_, _) =>
        {
            if (_enterPlayed) return;
            _enterPlayed = true;
            await PlayEnterAsync();
        };
        OnEnter();
    }

    // ============================================================
    // ★ 入场 / 切分类浮入动画（与关于页一致：透明+下移 → 指数/三次缓出）
    // ============================================================
    private bool _enterPlayed;
    private int _tabAnimVersion;

    private static void PrepIn(Control c, double y = 14, int opacityMs = 420, int moveMs = 520)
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

    private static void ShowIn(Control c, double opacity = 1)
    {
        c.Opacity = opacity;
        c.RenderTransform = TransformOperations.Parse("translateY(0px)");
    }

    private async Task PlayEnterAsync()
    {
        try
        {
            ShowIn(HeaderPanel);
            await Task.Delay(90);
            ShowIn(SettingsTabs);
            await Task.Delay(120);
            await PlayTabContentAsync(SettingsTabs.SelectedItem as TabItem, staggerMs: 45);
        }
        catch { }
    }

    /// <summary>把某个分类 Tab 里的行卡片依次浮入（切换分类时也会调用）</summary>
    private async Task PlayTabContentAsync(TabItem? tab, int staggerMs = 40)
    {
        try
        {
            if (tab?.Content is not Panel panel) return;
            var items = panel.Children.OfType<Control>().ToList();
            if (items.Count == 0) return;

            int version = ++_tabAnimVersion;
            foreach (var it in items) PrepIn(it, 14);
            await Task.Delay(20);

            foreach (var it in items)
            {
                if (version != _tabAnimVersion) return; // 正在快速切换 → 让最新那次接管
                ShowIn(it);
                await Task.Delay(staggerMs);
            }
        }
        catch { }
    }

    /// <summary>切换设置分类 Tab → 新分类内容逐行浮入（忽略 Tab 内部 ComboBox 冒泡上来的 SelectionChanged）</summary>
    private void SettingsTabs_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, SettingsTabs)) return;
        if (!_enterPlayed) return; // 首次进入由 PlayEnterAsync 统一编排
        _ = PlayTabContentAsync(SettingsTabs.SelectedItem as TabItem, staggerMs: 35);
    }

    // ============================================================
    // ★ 设置锁（更改设置需要安全码）
    // ============================================================

    /// <summary>
    /// 进入设置页时调用：重置解锁状态，并按配置决定是否上锁。
    /// </summary>
    public void OnEnter()
    {
        _isUnlocked = false;
        ApplyLockState();
        LoadAdminStartState();

        // 外部可能改过配置（如关闭确认框的「不再询问」），Frame 缓存复用时同步回控件
        var minTray = this.FindControl<ToggleSwitch>("MinTraySwitch");
        if (minTray != null)
        {
            _isInitializing = true;
            minTray.IsChecked = _config.MinimizeToTrayOnClose;
            _isInitializing = false;
        }
    }

    /// <summary>安全码是否已开启且已设置</summary>
    private static bool HasSecurityCode()
    {
        try
        {
            var c = ConfigManager.Instance;
            return c.QuitPasswordEnabled && !string.IsNullOrEmpty(c.QuitPassword);
        }
        catch { return false; }
    }

    /// <summary>「更改设置需要安全码」是否生效（必须已开启安全码）</summary>
    private static bool IsSettingsProtectionActive()
    {
        try
        {
            return ConfigManager.Instance.ProtectSettingsEnabled && HasSecurityCode();
        }
        catch { return false; }
    }

    /// <summary>按当前状态刷新锁：内容禁用 + 显示解锁面板</summary>
    private void ApplyLockState()
    {
        bool locked = IsSettingsProtectionActive() && !_isUnlocked;

        var overlay = this.FindControl<Border>("SettingsLockOverlay");
        var scroll = this.FindControl<ScrollViewer>("SettingsScrollViewer");
        var error = this.FindControl<TextBlock>("UnlockErrorText");
        var box = this.FindControl<TextBox>("UnlockCodeBox");

        if (overlay != null) overlay.IsVisible = locked;
        if (scroll != null) scroll.IsEnabled = !locked;
        if (error != null) error.IsVisible = false;

        if (locked)
        {
            if (box != null)
            {
                box.Text = "";
                try { box.Focus(); } catch { }
            }

            if (!_lockLogged)
            {
                LogService.Log("设置页已锁定（更改设置需要安全码）", "配置");
                _lockLogged = true;
            }
        }
        else
        {
            _lockLogged = false;
        }
    }

    private void UnlockCodeBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        TryUnlock();
    }

    private void UnlockButton_Click(object? sender, RoutedEventArgs e) => TryUnlock();

    private void TryUnlock()
    {
        var box = this.FindControl<TextBox>("UnlockCodeBox");
        var error = this.FindControl<TextBlock>("UnlockErrorText");
        var input = box?.Text ?? "";

        string correct;
        try { correct = ConfigManager.Instance.QuitPassword; }
        catch { correct = ""; }

        if (string.IsNullOrEmpty(correct) || input != correct)
        {
            if (error != null)
            {
                error.Text = "安全码错误";
                error.IsVisible = true;
            }

            if (box != null)
            {
                box.Text = "";
                try { box.Focus(); } catch { }
            }

            LogService.Log("设置页解锁失败：安全码错误", "配置");
            return;
        }

        _isUnlocked = true;
        LogService.Log("设置页已解锁", "配置");
        ApplyLockState();
    }

    /// <summary>弹出安全码验证对话框（用于保护安全码自身）</summary>
    private async Task<bool> VerifyCurrentCodeAsync(string title, string prompt)
    {
        try
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            if (owner == null) return false;

            var dialog = new QuitPasswordDialog(title, prompt, "确认", "安全码错误", "安全码");
            await dialog.ShowDialog(owner);
            return dialog.Verified;
        }
        catch (Exception ex)
        {
            LogService.Log($"安全码验证异常: {ex.Message}", "配置");
            return false;
        }
    }

    // ============================================================
    // 音效文件
    // ============================================================
    private void LoadSoundFiles()
    {
        try
        {
            var combo = this.FindControl<ComboBox>("ClickSoundFileComboBox");
            if (combo == null) return;

            var files = ClickSoundService.GetAvailableSounds();
            combo.ItemsSource = files;

            var current = _config.ClickSoundFile;
            var idx = Array.IndexOf(files, current);
            if (idx < 0)
            {
                idx = files.Length > 0 ? 0 : -1;
                if (idx >= 0) _config.ClickSoundFile = files[idx];
            }

            combo.SelectedIndex = idx;

            var hint = this.FindControl<TextBlock>("SoundsHintText");
            if (hint != null && files.Length == 0)
            {
                hint.Text = $"Sounds 目录里没有 .wav 文件\n路径: {ClickSoundService.SoundsDir}";
            }
        }
        catch (Exception ex)
        {
            LogService.Log($"加载音效文件失败: {ex.Message}", "音效");
        }
    }

    private void ClickSoundFileComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        var combo = sender as ComboBox;
        if (combo?.SelectedItem is string fileName)
        {
            _config.ClickSoundFile = fileName;
            ClickSoundService.Instance.Reload();
            MainWindow.PushToast("点击音效", $"已切换到: {fileName}");
        }
    }

    private void RefreshSounds_Click(object? sender, RoutedEventArgs e)
    {
        var backup = _isInitializing;
        _isInitializing = true;
        LoadSoundFiles();
        _isInitializing = backup;

        var files = ClickSoundService.GetAvailableSounds();
        MainWindow.PushToast("音效列表", $"共找到 {files.Length} 个 .wav 文件");
    }

    private void PreviewSound_Click(object? sender, RoutedEventArgs e)
    {
        ClickSoundService.Instance.Preview();
    }

    // ============================================================
    // 图库位置
    // ============================================================
    private void UpdateGalleryPathDisplay()
    {
        try
        {
            var box = this.FindControl<TextBox>("GalleryPathBox");
            if (box == null) return;

            var cfg = ConfigManager.Instance;
            box.Text = cfg.GalleryPath;

            if (cfg.IsDefaultGalleryPath)
                box.Watermark = "默认路径 (%APPDATA%\\SchoolBusytools\\gallery)";
            else
                box.Watermark = "";
        }
        catch { }
    }

    private async void BrowseGalleryPath_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(
                new Avalonia.Platform.Storage.FolderPickerOpenOptions
                {
                    Title = "选择图库保存位置",
                    AllowMultiple = false
                });

            if (folders == null || folders.Count == 0) return;

            var picked = folders[0];
            var path = picked.Path.LocalPath;
            if (string.IsNullOrEmpty(path)) return;

            ConfigManager.Instance.GalleryPath = path;
            UpdateGalleryPathDisplay();

            MainWindow.PushToast("图库位置", $"已切换到:\n{path}");
            LogService.Log($"图库位置已更改: {path}", "图库");
        }
        catch (Exception ex)
        {
            MainWindow.PushToast("选择失败", ex.Message);
        }
    }

    private void OpenGalleryPath_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var path = ConfigManager.Instance.GalleryPath;
            System.IO.Directory.CreateDirectory(path);

            if (OperatingSystem.IsWindows())
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                System.Diagnostics.Process.Start("open", path);
            else
                System.Diagnostics.Process.Start("xdg-open", path);
        }
        catch (Exception ex)
        {
            MainWindow.PushToast("打开失败", ex.Message);
        }
    }

    private void ResetGalleryPath_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var defaultPath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SchoolBusytools", "gallery");

            ConfigManager.Instance.GalleryPath = defaultPath;
            UpdateGalleryPathDisplay();

            MainWindow.PushToast("图库位置", "已重置为默认路径");
        }
        catch (Exception ex)
        {
            MainWindow.PushToast("重置失败", ex.Message);
        }
    }

    // ============================================================
    // WiFi 认证
    // ============================================================
    private void SaveCredentials_Click(object? sender, RoutedEventArgs e)
    {
        var usernameBox = this.FindControl<TextBox>("UsernameBox");
        var passwordBox = this.FindControl<TextBox>("PasswordBox");

        var u = usernameBox?.Text?.Trim() ?? "";
        var p = passwordBox?.Text ?? "";
        if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p))
        {
            MainWindow.PushToast("保存失败", "账号和密码不能为空");
            return;
        }

        _config.Username = u;
        _config.Password = p;
        MainWindow.PushToast("设置已保存", "认证凭据已更新并加密存储。");
    }

    // ============================================================
    // 主题
    // ============================================================
    private void ThemeModeComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        var combo = sender as ComboBox;
        if (combo == null) return;

        string mode = combo.SelectedIndex switch
        {
            0 => "Light",
            1 => "Dark",
            _ => "Default",
        };

        _config.ThemeMode = mode;
        App.ApplyTheme(mode);
        WindowBackdropService.RefreshAll();

        string display = mode switch
        {
            "Light" => "浅色",
            "Dark"  => "深色",
            _       => "跟随系统",
        };
        MainWindow.PushToast("主题", $"已切换为{display}模式");
    }

    // ============================================================
    // 窗口材质
    // ============================================================
    private void WindowBackdropComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        var combo = sender as ComboBox;
        if (combo == null) return;

        string mode = combo.SelectedIndex switch
        {
            0 => "Mica",
            1 => "Acrylic",
            _ => "None",
        };

        _config.WindowBackdrop = mode;

        if (Avalonia.Application.Current?.ApplicationLifetime is
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (desktop.MainWindow is Avalonia.Controls.Window main)
            {
                if (!WindowBackdropService.IsTransparentModeSupported(main) &&
                    (mode == "Mica" || mode == "Acrylic"))
                {
                    MainWindow.PushToast("窗口材质",
                        "云母/亚克力需要 Win11 + 深色模式，已回退到不透明背景");
                }

                WindowBackdropService.Apply(main, mode);
            }
        }

        string display = mode switch
        {
            "Mica"    => "云母",
            "Acrylic" => "亚克力",
            _         => "无",
        };
        MainWindow.PushToast("窗口材质", $"已切换为: {display}");
    }

    // ============================================================
    // 点击音效
    // ============================================================
    private void ClickSoundSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("ClickSoundSwitch");
        _config.ClickSoundEnabled = sw?.IsChecked == true;
        MainWindow.PushToast("点击音效",
            _config.ClickSoundEnabled ? "已开启" : "已关闭");
    }

    private void ClickSoundVolumeSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isInitializing) return;
        int volume = (int)e.NewValue;
        _config.ClickSoundVolume = volume;

        var text = this.FindControl<TextBlock>("ClickSoundVolumeText");
        if (text != null) text.Text = volume.ToString();

        ClickSoundService.Instance.UpdateVolume(volume);
    }

    // ============================================================
    // 更新代理
    // ============================================================
    private void UpdateProxyComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        var combo = sender as ComboBox;
        if (combo == null) return;

        string proxy = combo.SelectedIndex switch
        {
            1 => "https://gh-proxy.com/",
            2 => "https://gh-proxy.org/",
            3 => "https://v4.gh-proxy.org/",
            4 => "https://v6.gh-proxy.org/",
            _ => "",
        };

        _config.UpdateProxy = proxy;

        string display = combo.SelectedIndex switch
        {
            1 => "gh-proxy.com",
            2 => "gh-proxy.org",
            3 => "v4.gh-proxy.org",
            4 => "v6.gh-proxy.org",
            _ => "直连",
        };
        MainWindow.PushToast("更新代理", $"已切换为: {display}");
    }

    // ============================================================
    // ★ 更新：自动检测最佳线路
    // ============================================================
    // ============================================================
    // ★ 全局多语：界面语言
    // ============================================================
    private void LanguageComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        var combo = this.FindControl<ComboBox>("LanguageComboBox");
        if (combo == null) return;
        var code = combo.SelectedIndex == 1 ? LocalizationService.English : LocalizationService.Chinese;
        if (code == LocalizationService.Current) return;
        LocalizationService.SetLanguage(code);
        MainWindow.PushToast("语言 / Language",
            code == LocalizationService.English ? "Language switched to English" : "已切换为简体中文", 3);
    }

    private void UpdateProxyAutoSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("UpdateProxyAutoSwitch");
        if (sw == null) return;
        _config.UpdateProxyAuto = sw.IsChecked == true;
        UpdateBestLineHint();
        MainWindow.PushToast("更新线路",
            _config.UpdateProxyAuto ? "已开启：更新前自动检测最佳线路" : "已关闭：使用手动选择的线路");
    }

    private void UpdateBestLineHint()
    {
        try
        {
            var t = this.FindControl<TextBlock>("BestLineStatusText");
            if (t == null) return;
            if (_config.UpdateProxyAuto)
            {
                var name = UpdateService.Instance.BestLineName;
                t.Text = string.IsNullOrEmpty(name)
                    ? "更新前会自动实测下载速度并选最快线路；点右侧可立即检测"
                    : $"上次测速最快：{name}";
            }
            else t.Text = "已关闭自动检测，将使用上方手动选择的线路";
        }
        catch { }
    }

    private async void DetectBestLineButton_Click(object? sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        var t = this.FindControl<TextBlock>("BestLineStatusText");
        if (btn != null) btn.IsEnabled = false;
        try
        {
            if (t != null) t.Text = "正在实测各线路下载速度（每条 2MB 样本）…";
            var results = await UpdateService.Instance.DetectBestLineAsync();
            if (results.Count == 0) { if (t != null) t.Text = "检测失败：没有线路结果"; return; }

            var best = results.Where(r => r.MBps > 0).OrderByDescending(r => r.MBps).FirstOrDefault();
            var summary = string.Join("  ·  ", results.Select(r => $"{r.Name} {(r.MBps > 0 ? $"{r.MBps:F2}MB/s" : "失败")}"));

            if (best.Name != null)
            {
                // 把最佳线路写入手动线路设置并同步下拉框
                var idx = Array.FindIndex(UpdateService.LineCandidates, c => c.Prefix == best.Prefix);
                var combo = this.FindControl<ComboBox>("UpdateProxyComboBox");
                if (combo != null) combo.SelectedIndex = idx >= 0 ? idx : 0;
                _config.UpdateProxy = best.Prefix;

                if (t != null) t.Text = $"最快线路：{best.Name}（{best.MBps:F2} MB/s） · {summary}";
                MainWindow.PushToast("更新线路", $"已选择最快线路：{best.Name}（{best.MBps:F2} MB/s）");
            }
            else if (t != null) t.Text = $"全部线路均失败：{summary}";
        }
        catch (Exception ex)
        {
            if (t != null) t.Text = $"检测失败：{ex.Message}";
        }
        finally { if (btn != null) btn.IsEnabled = true; }
    }

    // ============================================================
    // 更新：下载方式 / 安装方式
    // ============================================================
    private void AutoDownloadSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("AutoDownloadSwitch");
        if (sw == null) return;
        _config.AutoDownloadUpdate = sw.IsChecked == true;
        MainWindow.PushToast("更新",
            _config.AutoDownloadUpdate ? "已开启自动下载" : "检测到更新后将先询问");
    }

    private void AutoInstallSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("AutoInstallSwitch");
        if (sw == null) return;
        _config.AutoInstallUpdate = sw.IsChecked == true;
        MainWindow.PushToast("更新",
            _config.AutoInstallUpdate ? "已开启自动安装" : "下载完成后将先询问");
    }

    // ============================================================
    // 通知
    // ============================================================
    private void AutoCollapseSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("AutoCollapseSwitch");
        var value = sw?.IsChecked == true;
        ToastHost.AutoCollapseOnNew = value;
        _config.AutoCollapseOnNewToast = value;
    }

    // ============================================================
    // 插件联动
    // ============================================================
    private void AutoActionSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("AutoActionSwitch");
        _config.AutoActionOnNotify = sw?.IsChecked == true;
        MainWindow.PushToast("插件联动",
            _config.AutoActionOnNotify ? "已开启：收到插件通知时播放提醒音频" : "已关闭");
    }

    /// <summary>插件联动音频选择</summary>
    private void AutoActionAudioComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (sender is ComboBox { SelectedItem: string fileName } && !string.IsNullOrEmpty(fileName))
            _config.AutoActionAudio = fileName;
    }

    private void AutoActionAudioPreview_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var combo = this.FindControl<ComboBox>("AutoActionAudioComboBox");
            var fileName = combo?.SelectedItem as string ?? _config.AutoActionAudio;
            if (string.IsNullOrEmpty(fileName)) fileName = _config.ClickSoundFile;
            ClickSoundService.Instance.PlayNamed(fileName);
            MainWindow.PushToast("试听", $"正在播放：{fileName}");
        }
        catch (Exception ex) { MainWindow.PushToast("试听失败", ex.Message); }
    }

    private void AutoActionUrlBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<TextBox>("AutoActionUrlBox");
        var text = box?.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text)) return;
        _config.AutoActionUrl = text;
    }

    private void AutoActionCountBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<NumericUpDown>("AutoActionCountBox");
        if (box?.Value is decimal v) _config.AutoActionOpenCount = (int)v;
    }

    private void AutoActionIntervalBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<NumericUpDown>("AutoActionIntervalBox");
        if (box?.Value is decimal v) _config.AutoActionOpenIntervalMs = (int)v;
    }

    private void AutoActionVolumeBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<NumericUpDown>("AutoActionVolumeBox");
        if (box?.Value is decimal v) _config.AutoActionVolume = (int)v;
    }

    private void AutoActionHoldBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<NumericUpDown>("AutoActionHoldBox");
        if (box?.Value is decimal v) _config.AutoActionVolumeHoldSeconds = (int)v;
    }

    private void OverlaySwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("OverlaySwitch");
        _config.AutoActionShowOverlay = sw?.IsChecked == true;
    }

    private void OverlaySecondsBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<NumericUpDown>("OverlaySecondsBox");
        if (box?.Value is decimal v) _config.AutoActionOverlaySeconds = (int)v;
    }

    // ============================================================
    // 密码确认框
    // ============================================================
    private void PasswordPromptSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("PasswordPromptSwitch");
        _config.PasswordPromptEnabled = sw?.IsChecked == true;
        MainWindow.PushToast("密码确认框",
            _config.PasswordPromptEnabled ? "已启用" : "已禁用");
    }

    private void PasswordPromptSecondsBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<NumericUpDown>("PasswordPromptSecondsBox");
        if (box?.Value is decimal v) _config.PasswordPromptSeconds = (int)v;
    }

    private void PasswordPromptPasswordBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var box = this.FindControl<TextBox>("PasswordPromptPasswordBox");
        var text = box?.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text)) return;
        _config.PasswordPromptPassword = text;
        MainWindow.PushToast("密码确认框", "密码已更新");
    }

    // ============================================================
    // 程序选项
    // ============================================================
    private void AutoStartSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("AutoStartSwitch");
        if (sw == null) return;
        bool value = sw.IsChecked == true;

        try
        {
            AutoStartManager.Apply(value);

            // ★ 以注册表真实状态为准：写失败/未生效时不让开关假装成功
            bool actual = AutoStartManager.IsEnabled();
            if (actual != value) throw new Exception("注册表写入未生效");

            _config.AutoStartOnBoot = value;

            // ★ 与「以管理员身份启动」互斥：两个开关同时开 = 登录时启动两次
            if (value && _adminTaskExists)
                _ = ApplyAdminStartAsync(false);

            MainWindow.PushToast("开机自启动", value ? "已开启" : "已关闭");
        }
        catch (Exception ex)
        {
            bool actual = AutoStartManager.IsEnabled();
            _isInitializing = true;
            sw.IsChecked = actual;
            _isInitializing = false;
            _config.AutoStartOnBoot = actual;
            MainWindow.PushToast("设置失败", ex.Message);
        }
    }

    private void AutoStartMinimizedSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("AutoStartMinimizedSwitch");
        var value = sw?.IsChecked == true;
        _config.AutoStartMinimized = value;

        MainWindow.PushToast("自启动隐藏",
            value ? "开机后自动隐藏到托盘" : "开机后显示主窗口");
    }

    // ============================================================
    // 以管理员身份启动（最高权限计划任务，免 UAC）
    // ============================================================
    private const string AdminTaskName = "VaelAdminStart";
    private bool _adminInit;
    private bool _adminTaskExists;
    private bool _adminBusy;

    private void AdminStartSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_adminInit || _isInitializing || _adminBusy) return;
        _ = ApplyAdminStartAsync(AdminStartSwitch.IsChecked == true);
    }

    private async Task ApplyAdminStartAsync(bool enable)
    {
        if (_adminBusy) return;
        _adminBusy = true;
        try
        {
            var exePath = Environment.ProcessPath
                          ?? System.IO.Path.Combine(AppContext.BaseDirectory, "SBtools.exe");
            var args = enable
                ? $"/create /tn \"{AdminTaskName}\" /tr \"\\\"{exePath}\\\" --autostart\" /sc onlogon /rl highest /delay 0000:10 /f"
                : $"/delete /tn \"{AdminTaskName}\" /f";

            var (code, output) = await RunProcessAsync("schtasks", args);

            // ★ 以真实查询结果为准（schtasks 输出本地化，不能只看文案/退出码）
            var (qcode, _) = await RunProcessAsync("schtasks", $"/query /tn \"{AdminTaskName}\"");
            bool exists = qcode == 0;
            _adminTaskExists = exists;
            LogService.Log($"管理员自启 {(enable ? "创建" : "删除")} 结果: {code} {output}", "设置");

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _adminInit = true;
                if (AdminStartSwitch != null) AdminStartSwitch.IsChecked = exists;
                if (AdminStartStatusText != null)
                    AdminStartStatusText.Text = exists
                        ? "已启用：登录时以最高权限自动启动（无需 UAC 确认）"
                        : (enable ? "创建失败：请以管理员身份运行程序后重试" : "未启用");
                _adminInit = false;

                if (enable && exists)
                {
                    // ★ 管理员自启成功 → 停用普通 Run 键自启，避免登录时启动两次
                    try
                    {
                        AutoStartManager.Apply(false);
                        _config.AutoStartOnBoot = false;
                        _isInitializing = true;
                        if (AutoStartSwitch != null) AutoStartSwitch.IsChecked = false;
                        _isInitializing = false;
                    }
                    catch { }
                }
            });
        }
        catch (Exception ex)
        {
            var (qcode, _) = await RunProcessAsync("schtasks", $"/query /tn \"{AdminTaskName}\"");
            _adminTaskExists = qcode == 0;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _adminInit = true;
                if (AdminStartSwitch != null) AdminStartSwitch.IsChecked = _adminTaskExists;
                _adminInit = false;
                if (AdminStartStatusText != null) AdminStartStatusText.Text = $"操作失败: {ex.Message}";
            });
        }
        finally { _adminBusy = false; }
    }

    private async void LoadAdminStartState()
    {
        try
        {
            var (code, _) = await RunProcessAsync("schtasks", $"/query /tn \"{AdminTaskName}\"");
            var exists = code == 0;
            _adminTaskExists = exists;

            // ★ 旧 bug：初始化只信 config，系统真实状态与开关脱节。
            //   这里以注册表 / 计划任务真实状态为准回写，并把「两个自启动同时开」的旧配置收敛。
            bool runKey = OperatingSystem.IsWindows() && AutoStartManager.IsEnabled();
            bool runKeyChanged = false;
            if (OperatingSystem.IsWindows())
            {
                if (runKey != _config.AutoStartOnBoot) _config.AutoStartOnBoot = runKey;
                if (exists && runKey)
                {
                    try { AutoStartManager.Apply(false); runKey = false; runKeyChanged = true; _config.AutoStartOnBoot = false; } catch { }
                }
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _isInitializing = true;
                if (AutoStartSwitch != null && OperatingSystem.IsWindows()) AutoStartSwitch.IsChecked = runKey;
                _isInitializing = false;

                _adminInit = true;
                if (AdminStartSwitch != null) AdminStartSwitch.IsChecked = exists;
                if (AdminStartStatusText != null)
                    AdminStartStatusText.Text = exists
                        ? "已启用：登录时以最高权限自动启动（无需 UAC 确认）"
                        : "未启用";
                _adminInit = false;

                if (runKeyChanged)
                    MainWindow.PushToast("开机自启动", "检测到两种自启动同时开启，已保留管理员自启并关闭普通自启");
            });
        }
        catch { }
    }

    private static async Task<(int code, string output)> RunProcessAsync(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p == null) return (-1, "");
            var output = await p.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            var error = await p.StandardError.ReadToEndAsync().ConfigureAwait(false);
            await p.WaitForExitAsync().ConfigureAwait(false);
            return (p.ExitCode, output + error);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }

    private void MinTraySwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("MinTraySwitch");
        _config.MinimizeToTrayOnClose = sw?.IsChecked == true;
    }

    private void StartupAnimationSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("StartupAnimationSwitch");
        var value = sw?.IsChecked == true;
        _config.StartupAnimationEnabled = value;
        MainWindow.PushToast("启动动画", value ? "已开启" : "已关闭");
    }

    // ============================================================
    // ★ 退出安全码
    // ============================================================
    private async void QuitPasswordSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("QuitPasswordSwitch");
        if (sw == null) return;

        bool want = sw.IsChecked == true;

        // ★ 旧 bug：安全码还没设置时也能把开关打开，界面显示"已开启"但实际不生效。
        if (want && string.IsNullOrEmpty(_config.QuitPassword))
        {
            _isInitializing = true;
            sw.IsChecked = false;
            _isInitializing = false;

            MainWindow.PushToast("退出安全码", "请先在下方设置并保存安全码");
            return;
        }

        // ★ 关闭安全码前必须先验证当前安全码
        if (!want && HasSecurityCode())
        {
            bool passed = await VerifyCurrentCodeAsync("关闭安全码", "请输入当前安全码以关闭：");
            if (!passed)
            {
                _isInitializing = true;
                sw.IsChecked = true;
                _isInitializing = false;

                MainWindow.PushToast("退出安全码", "未通过验证，保持开启");
                return;
            }
        }

        _config.QuitPasswordEnabled = want;
        MainWindow.PushToast("退出安全码", want ? "已开启" : "已关闭");

        // 安全码关闭后，「更改设置需要安全码」自动失效
        ApplyLockState();
    }

    // ============================================================
    // ★ 更改设置需要安全码
    // ============================================================
    private void ProtectSettingsSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("ProtectSettingsSwitch");
        if (sw == null) return;

        bool want = sw.IsChecked == true;

        // 未开启安全码时该选项无意义，回退并提示
        if (want && !HasSecurityCode())
        {
            _isInitializing = true;
            sw.IsChecked = false;
            _isInitializing = false;

            MainWindow.PushToast("更改设置需安全码", "请先开启并设置上方的安全码");
            return;
        }

        _config.ProtectSettingsEnabled = want;
        MainWindow.PushToast("更改设置需安全码",
            want ? "已开启，下次进入设置页需验证" : "已关闭");
    }

    // ============================================================
    // ★ 限制浏览器访问网页
    // ============================================================
    private void UpdateBrowserBlockStatus()
    {
        try
        {
            var t = this.FindControl<TextBlock>("BrowserBlockStatusText");
            if (t == null) return;
            t.Text = _config.BrowserBlockEnabled
                ? (WebBlockService.IsAdmin() ? "已开启：浏览器联网已被防火墙拦截" : "已开启：防火墙规则生效中（当前非管理员）")
                : "未开启";
        }
        catch { }
    }

    private async void BrowserBlockSwitch_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var sw = this.FindControl<ToggleSwitch>("BrowserBlockSwitch");
        if (sw == null) return;
        bool want = sw.IsChecked == true;
        sw.IsEnabled = false;
        try
        {
            if (want)
            {
                var (ok, msg) = await WebBlockService.EnableAsync();
                if (!ok)
                {
                    _isInitializing = true; sw.IsChecked = false; _isInitializing = false;
                    MainWindow.PushToast("限制浏览器", msg, 6);
                    return;
                }
                _config.BrowserBlockEnabled = true;
                MainWindow.PushToast("限制浏览器", msg, 5);
            }
            else
            {
                var (ok, msg) = await WebBlockService.DisableAsync();
                if (!ok)
                {
                    _isInitializing = true; sw.IsChecked = true; _isInitializing = false;
                    MainWindow.PushToast("限制浏览器", msg, 6);
                    return;
                }
                _config.BrowserBlockEnabled = false;
                MainWindow.PushToast("限制浏览器", msg, 4);
            }
        }
        catch (Exception ex)
        {
            MainWindow.PushToast("限制浏览器", $"操作失败：{ex.Message}", 5);
            _isInitializing = true; sw.IsChecked = _config.BrowserBlockEnabled; _isInitializing = false;
        }
        finally
        {
            sw.IsEnabled = true;
            UpdateBrowserBlockStatus();
        }
    }

    private void BrowserBlockPreview_Click(object? sender, RoutedEventArgs e)
    {
        WebBlockService.Preview();
    }

    private async void SaveQuitPassword_Click(object? sender, RoutedEventArgs e)
    {
        var box = this.FindControl<TextBox>("QuitPasswordBox");
        var text = box?.Text ?? "";

        // ★ 已有安全码时，修改或清除都必须先验证当前安全码
        if (HasSecurityCode())
        {
            string current;
            try { current = _config.QuitPassword; } catch { current = ""; }

            if (text != current)
            {
                bool passed = await VerifyCurrentCodeAsync("修改安全码", "请输入当前安全码以确认：");
                if (!passed)
                {
                    MainWindow.PushToast("退出安全码", "未通过验证，未修改");
                    return;
                }
            }
        }

        try
        {
            _config.QuitPassword = text;

            if (string.IsNullOrEmpty(text))
            {
                _config.QuitPasswordEnabled = false;
                var sw = this.FindControl<ToggleSwitch>("QuitPasswordSwitch");
                if (sw != null) sw.IsChecked = false;

                MainWindow.PushToast("退出安全码", "已清除");
            }
            else
            {
                MainWindow.PushToast("退出安全码", "已保存");
            }

            LogService.Log("退出安全码已更新", "配置");

            // 安全码被清除后，「更改设置需要安全码」应立即失效
            ApplyLockState();
        }
        catch (Exception ex)
        {
            MainWindow.PushToast("保存失败", ex.Message);
        }
    }
}