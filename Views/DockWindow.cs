using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Newtonsoft.Json;
using SBtools.Models;
using SBtools.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using IOPath = System.IO.Path;

namespace SBtools.Views;

/// <summary>
/// Aqua Dock v2 —— 参照 / 抄 OpenDock (MIT, github.com/anujsingh-cse/opendock)：
///   · DockLayoutEngine：raised-cosine 悬停放大 + 邻居让位（真实重排布局：窗口宽度跟随 / 居中锚定 / 图标底边对齐）
///   · 点击运行中的应用：在前台→最小化，否则→恢复+置前；未运行→启动 + 弹跳
///   · 运行指示点、右键配置、空白处拖动
/// </summary>
public class DockWindow : Window
{
    public static DockWindow? Instance { get; private set; }

    // ===== 持久化状态（与旧版 dock_state.json 兼容） =====
    public sealed class DockState
    {
        public List<DockApp> Apps { get; set; } = new();
        public int X { get; set; } = -1;
        public int Y { get; set; } = -1;
        public bool Topmost { get; set; } = true;
        public bool Opened { get; set; }
    }
    public sealed class DockApp
    {
        public string Path { get; set; } = "";
        public string Label { get; set; } = "";
    }

    private static DockState _state = LoadState();
    private static readonly string StatePath = IOPath.Combine(ConfigManager.AppDataDir, "dock_state.json");

    private static DockState LoadState()
    {
        try
        {
            if (File.Exists(StatePath))
                return JsonConvert.DeserializeObject<DockState>(File.ReadAllText(StatePath)) ?? new DockState();
        }
        catch { }
        var s = new DockState();
        s.Apps.Add(new DockApp { Path = Environment.SystemDirectory + "\\notepad.exe", Label = "记事本" });
        s.Apps.Add(new DockApp { Path = Environment.SystemDirectory + "\\calc.exe", Label = "计算器" });
        s.Apps.Add(new DockApp { Path = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\explorer.exe", Label = "资源管理器" });
        return s;
    }

    private static void SaveState()
    {
        try { Directory.CreateDirectory(IOPath.GetDirectoryName(StatePath)!); File.WriteAllText(StatePath, JsonConvert.SerializeObject(_state, Formatting.Indented)); } catch { }
    }

    public static bool ShouldRestore => _state.Opened;

    // ===== 图标提取（Windows）：尽量取 256px 大图标 → PNG 缓存（失败回退 32px SHGetFileInfo） =====
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);
    [DllImport("shell32.dll", EntryPoint = "#727")]
    private static extern int SHGetImageList(int iImageList, ref Guid riid, out IntPtr ppv);
    [DllImport("comctl32.dll")]
    private static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
    private const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0, SHGFI_SYSICONINDEX = 0x4000;
    private const int SHIL_JUMBO = 0x4; // 256px
    private static readonly Guid IID_IImageList = new("46EB5926-582E-4017-9FDF-E8998DAA0950");

    private static readonly string IconCacheDir = IOPath.Combine(ConfigManager.AppDataDir, "dock_icons");

    private static System.Drawing.Bitmap? ExtractJumboIcon(string exePath)
    {
        try
        {
            var shfi = new SHFILEINFO();
            SHGetFileInfo(exePath, 0, ref shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_SYSICONINDEX);
            if (shfi.iIcon == 0) return null;
            var iid = IID_IImageList;
            int hr = SHGetImageList(SHIL_JUMBO, ref iid, out var himl);
            if (hr != 0 || himl == IntPtr.Zero) return null;
            var hIcon = ImageList_GetIcon(himl, shfi.iIcon, 0);
            if (hIcon == IntPtr.Zero) return null;
            using var icon = System.Drawing.Icon.FromHandle(hIcon);
            var bmp = icon.ToBitmap();
            DestroyIcon(hIcon);
            return bmp;
        }
        catch { return null; }
    }

    private static Bitmap? LoadAppIcon(string exePath)
    {
        try
        {
            if (!OperatingSystem.IsWindows() || !File.Exists(exePath)) return null;
            Directory.CreateDirectory(IconCacheDir);
            // 旧 key 是路径 hex 截 24 字符（= 前 12 字节）→ c:\windows\s... 的 notepad / calc 撞同一缓存！
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(exePath.ToLowerInvariant())))[..32];
            var cache = IOPath.Combine(IconCacheDir, key + "-jumbo.png"); // -jumbo：256px 新缓存（旧 32px 缓存弃用）
            if (File.Exists(cache)) return new Bitmap(cache);

            using (var big = ExtractJumboIcon(exePath))
            {
                if (big != null)
                {
                    big.Save(cache, System.Drawing.Imaging.ImageFormat.Png);
                    return new Bitmap(cache);
                }
            }

            var shfi = new SHFILEINFO();
            var h = SHGetFileInfo(exePath, 0, ref shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
            if (h == IntPtr.Zero || shfi.hIcon == IntPtr.Zero) return null;
            using (var icon = System.Drawing.Icon.FromHandle(shfi.hIcon))
            using (var bmp = icon.ToBitmap())
                bmp.Save(cache, System.Drawing.Imaging.ImageFormat.Png);
            DestroyIcon(shfi.hIcon);
            return new Bitmap(cache);
        }
        catch { return null; }
    }

    // ===== Win32：激活窗口 =====
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    private const int SW_MINIMIZE = 6, SW_RESTORE = 9;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // ===== 布局常量（DockLayoutEngine 移植） =====
    private const double BaseSize = 46;      // 静息图标格
    private const double MaxSize = 78;       // 光标下最大
    private const double MagnifyRange = 120; // raised-cosine 衰减半径
    private const double Gap = 4;
    private const double PadX = 14;
    private const double CanvasH = 92;       // 初始高度（随后按内容动态收缩：maxCur + 12）
    private double _bottomY = 86;            // 图标底边（画布坐标，随高度变化）

    private sealed class Tile
    {
        public DockApp? App;        // null = 「+」按钮
        public required Grid Root;
        public Border? IconHost;
        public TextBlock? Glyph;
        public Ellipse? Dot;
        public double CurSize = BaseSize;
        public DateTime BounceAt = DateTime.MinValue;
    }

    private readonly Border _card;
    private readonly Canvas _canvas = new();
    private readonly List<Tile> _tiles = new();
    private readonly Avalonia.Threading.DispatcherTimer _anim = new() { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly Avalonia.Threading.DispatcherTimer _runCheck = new() { Interval = TimeSpan.FromSeconds(2) };
    // 光标相对「锚定中心（DIP）」的 X 偏移 —— 不随窗口宽度变化，避免居中重排→光标坐标变化→再重排 的反馈抖动
    private double _relCursorX = double.NaN;
    private double? _anchorCenterX;
    private double? _anchorBottomY;
    private double AnchorCenter => _anchorCenterX ?? (Position.X / (RenderScaling <= 0 ? 1 : RenderScaling) + Width / 2.0);
    private double AnchorBottom => _anchorBottomY ?? (Position.Y / (RenderScaling <= 0 ? 1 : RenderScaling) + Height);

    public DockWindow()
    {
        Instance = this;
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Topmost = _state.Topmost;
        Title = "Aqua Dock";
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _canvas.Width = 300;
        _canvas.Height = CanvasH;
        _card = new Border
        {
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(PadX, 0, PadX, 0),
            ClipToBounds = false,
            BoxShadow = BoxShadows.Parse("0 12 30 0 #66000000"),
            Child = _canvas,
        };
        Content = _card;

        RebuildIcons();
        ApplyMaterial(SimpleWidgetWindow.Material);
        SimpleWidgetWindow.MaterialChanged += ApplyMaterial;

        Width = 300;
        Height = CanvasH;
        if (_state.X >= 0 && _state.Y >= 0)
            Position = new PixelPoint(_state.X, _state.Y);
        else
            Position = new PixelPoint(
                Math.Max(40, (int)((Screens.Primary?.WorkingArea.Width ?? 1400) / 2 - 150)),
                (Screens.Primary?.WorkingArea.Bottom ?? 900) - (int)CanvasH - 4);

        // 右键 → 配置；左键空白 → 拖动
        PointerPressed += (_, e) =>
        {
            var pt = e.GetCurrentPoint(this);
            var isTouch = e.Pointer.Type is PointerType.Touch or PointerType.Pen;
            if (pt.Properties.IsRightButtonPressed) { OpenConfig(); e.Handled = true; }
            else if (pt.Properties.IsLeftButtonPressed || isTouch) BeginMoveDrag(e);
        };
        PointerReleased += (_, _) =>
        {
            try
            {
                var sc = RenderScaling <= 0 ? 1 : RenderScaling;
                _anchorCenterX = Position.X / sc + Width / 2.0;
                _anchorBottomY = Position.Y / sc + Height;
            }
            catch { }
        };

        Opened += (_, _) =>
        {
            _state.Opened = true; SaveState();
            var sc0 = RenderScaling <= 0 ? 1 : RenderScaling;
            _anchorCenterX = Position.X / sc0 + Width / 2.0;
            _anchorBottomY = Position.Y / sc0 + Height;
            ApplyLayout(force: true);
        };

        _anim.Tick += (_, _) => OnTick();
        _anim.Start();
        _runCheck.Tick += (_, _) => UpdateRunningDots();
        _runCheck.Start();

        Closing += (_, _) =>
        {
            _state.X = Position.X; _state.Y = Position.Y;
            _state.Topmost = Topmost; _state.Opened = false;
            SaveState();
        };
        Closed += (_, _) =>
        {
            SimpleWidgetWindow.MaterialChanged -= ApplyMaterial;
            _anim.Stop(); _runCheck.Stop();
            if (Instance == this) Instance = null;
        };

        UpdateRunningDots();
        ApplyLayout(force: true);
    }

    /// <summary>小组件页 / 会话恢复入口：已开则聚焦，未开则创建</summary>
    public static DockWindow ShowOrCreate()
    {
        if (Instance != null) { Instance.Activate(); return Instance; }
        var w = new DockWindow();
        w.Show();
        return w;
    }

    // ============================================================
    // 图标条
    // ============================================================
    private void RebuildIcons()
    {
        _canvas.Children.Clear();
        _tiles.Clear();

        foreach (var app in _state.Apps)
            _tiles.Add(BuildTile(app));

        // 「+」添加按钮
        _tiles.Add(BuildTile(null));

        foreach (var t in _tiles) _canvas.Children.Add(t.Root);
    }

    private Tile BuildTile(DockApp? app)
    {
        var grid = new Grid
        {
            Width = BaseSize, Height = BaseSize,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        };

        Tile tile;
        if (app == null)
        {
            var plus = new TextBlock
            {
                Text = "＋", FontSize = 24, Opacity = 0.55,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            grid.Children.Add(plus);
            tile = new Tile { Root = grid, Glyph = plus };
        }
        else
        {
            var icon = LoadAppIcon(app.Path);
            var host = new Border { Margin = new Thickness(3), Background = Brushes.Transparent };
            if (icon != null)
            {
                host.Background = new ImageBrush(icon) { Stretch = Stretch.Uniform };
                try { RenderOptions.SetBitmapInterpolationMode(host, BitmapInterpolationMode.HighQuality); } catch { }
            }
            grid.Children.Add(host);

            var fallback = new TextBlock
            {
                Text = "\uE7B8", FontSize = 22,
                FontFamily = new FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = icon == null,
            };
            grid.Children.Add(fallback);

            var dot = new Ellipse
            {
                Width = 5, Height = 5,
                Fill = Brushes.White, Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 1),
            };
            grid.Children.Add(dot);

            ToolTip.SetTip(grid, app.Label);
            tile = new Tile { Root = grid, IconHost = host, Glyph = fallback, Dot = dot, App = app };
        }

        grid.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grid).Properties.IsLeftButtonPressed &&
                e.Pointer.Type is not (PointerType.Touch or PointerType.Pen)) return;
            e.Handled = true;
            OnTileClick(tile);
        };
        return tile;
    }

    private void OnTileClick(Tile t)
    {
        if (t.App == null) { OpenConfig(); return; }

        try
        {
            var exeName = IOPath.GetFileNameWithoutExtension(t.App.Path);
            var procs = Process.GetProcessesByName(exeName);
            var withWindow = procs.FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero);

            if (withWindow != null)
            {
                var h = withWindow.MainWindowHandle;
                if (GetForegroundWindow() == h) ShowWindow(h, SW_MINIMIZE);        // 前台 → 最小化（mac dock 行为）
                else
                {
                    if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
                    SetForegroundWindow(h);
                }
                return;
            }

            Process.Start(new ProcessStartInfo(t.App.Path) { UseShellExecute = true });
            t.BounceAt = DateTime.Now; // 启动弹跳
        }
        catch (Exception ex)
        {
            MainWindow.PushToast("Dock", $"无法打开：{ex.Message}", 4);
        }
    }

    // ============================================================
    // 布局（抄 OpenDock 的 raised-cosine）+ 逐帧平滑
    // ============================================================
    private void OnTick()
    {
        try
        {
            // 光标屏幕坐标 → 相对锚定中心的 DIP 偏移（窗口宽度变化时不变 → 不会振荡）
            if (GetCursorPos(out var cp))
            {
                var scale = RenderScaling <= 0 ? 1 : RenderScaling;
                double rel = cp.X / scale - AnchorCenter;
                // ★ 同时检查 Y：光标不在 Dock 这一条上（例如屏幕上方）时不该放大
                double cy = cp.Y / scale;
                double top = Position.Y / scale;
                bool inY = cy >= top - 12 && cy <= top + Height + 12;
                _relCursorX = (inY && Math.Abs(rel) <= 340) ? rel : double.NaN;
            }
            ApplyLayout(force: false);
        }
        catch { }
    }

    private void ApplyLayout(bool force)
    {
        int n = _tiles.Count;
        if (n == 0) return;

        // 1) 目标尺寸：OpenDock DockLayoutEngine.ComputeLayout 的 raised-cosine falloff
        var targets = new double[n];
        for (int i = 0; i < n; i++)
        {
            double size = BaseSize;
            if (!double.IsNaN(_relCursorX))
            {
                // 与 OpenDock DockLayoutEngine 一致：按“静息中心”算距离；这里中心以 Dock 中轴为 0
                double centerOffset = (i - (n - 1) / 2.0) * (BaseSize + Gap);
                double d = Math.Abs(_relCursorX - centerOffset);
                if (d < MagnifyRange)
                {
                    double falloff = 0.5 * (1 + Math.Cos(Math.PI * d / MagnifyRange));
                    size = BaseSize + (MaxSize - BaseSize) * falloff;
                }
            }
            targets[i] = size;
        }

        // 2) 平滑
        bool changed = force;
        double total = 0;
        for (int i = 0; i < n; i++)
        {
            var t = _tiles[i];
            if (force) t.CurSize = targets[i];
            else
            {
                var next = t.CurSize + (targets[i] - t.CurSize) * 0.30;
                if (Math.Abs(targets[i] - next) < 0.05) next = targets[i];
                if (Math.Abs(next - t.CurSize) > 0.01) changed = true;
                t.CurSize = next;
            }
            total += t.CurSize + Gap;
        }
        total -= Gap;

        if (!changed) return;

        // 3) 窗口尺寸跟随：宽度居中锚定；高度 = 最大图标 + 12（没有悬停时贴合图标，不再留一块空背景），底边锚定
        double maxCur = 0;
        foreach (var t in _tiles) maxCur = Math.Max(maxCur, t.CurSize);
        double newW = total + PadX * 2;
        double newH = maxCur + 12;
        var sc = RenderScaling <= 0 ? 1 : RenderScaling;
        if (Math.Abs(Width - newW) > 0.4 || Math.Abs(Height - newH) > 0.4)
        {
            double cx = AnchorCenter;
            double cb = AnchorBottom;
            Width = newW;
            Height = newH;
            _canvas.Height = newH;
            _bottomY = newH - 6;
            Position = new PixelPoint(
                (int)Math.Round((cx - newW / 2.0) * sc),
                (int)Math.Round((cb - newH) * sc));
        }
        _canvas.Width = total;

        // 4) 摆放：底边对齐，弹跳
        double x = 0;
        for (int i = 0; i < n; i++)
        {
            var t = _tiles[i];
            double s = t.CurSize;
            double bounce = 0;
            var age = (DateTime.Now - t.BounceAt).TotalMilliseconds;
            if (age >= 0 && age < 420) bounce = -Math.Sin(age / 420.0 * Math.PI) * 16;

            Canvas.SetLeft(t.Root, x);
            Canvas.SetTop(t.Root, _bottomY - s + bounce);
            t.Root.Width = s;
            t.Root.Height = s;
            x += s + Gap;
        }
    }

    private void UpdateRunningDots()
    {
        try
        {
            var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
            {
                try { running.Add(p.ProcessName); } catch { }
            }
            foreach (var t in _tiles)
            {
                if (t.Dot == null || t.App == null) continue;
                var n = IOPath.GetFileNameWithoutExtension(t.App.Path);
                t.Dot.Opacity = running.Contains(n) ? 0.9 : 0;
            }
        }
        catch { }
    }

    // ============================================================
    // 材质
    // ============================================================
    private void ApplyMaterial(SimpleWidgetWindow.MatInfo m)
    {
        try
        {
            Background = Brushes.Transparent;
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
            TransparencyBackgroundFallback = new SolidColorBrush(Color.Parse("#FF14161C"));
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd != IntPtr.Zero)
            {
                int sysBd = 0;
                _ = DwmSetWindowAttribute(hwnd, 38, ref sysBd, 4);
                int pref = 2;
                _ = DwmSetWindowAttribute(hwnd, 33, ref pref, 4);
                int none = unchecked((int)0xFFFFFFFE);
                _ = DwmSetWindowAttribute(hwnd, 34, ref none, 4);
            }
        }
        catch { }

        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        };
        brush.GradientStops.Add(new GradientStop(Color.Parse(m.GradFrom), 0));
        brush.GradientStops.Add(new GradientStop(Color.Parse(m.GradTo), 1));
        _card.Background = brush;
        _card.BorderBrush = Brush.Parse(m.Gloss ? "#40FFFFFF" : "#2EFFFFFF");
        _card.BorderThickness = new Thickness(1);
    }

    // ============================================================
    // 配置窗：添加/删除应用、置顶
    // ============================================================
    private void OpenConfig()
    {
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 8 };
        var w = new Window
        {
            Title = "Aqua Dock · 配置",
            Width = 420, Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        panel.Children.Add(new TextBlock
        {
            Text = "应用列表（点图标：运行中→前台/最小化，未运行→启动；右键 Dock 空白处打开本窗）",
            FontSize = 12, Opacity = 0.6, TextWrapping = TextWrapping.Wrap,
        });

        var list = new StackPanel { Spacing = 4 };
        void RefreshList()
        {
            list.Children.Clear();
            foreach (var app in _state.Apps)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new TextBlock
                {
                    Text = $"{app.Label}  ·  {IOPath.GetFileName(app.Path)}",
                    VerticalAlignment = VerticalAlignment.Center, FontSize = 13,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                Grid.SetColumn(name, 0);
                row.Children.Add(name);
                var del = new Button { Content = "移除", Padding = new Thickness(10, 2), FontSize = 12, Tag = app };
                Grid.SetColumn(del, 1);
                del.Click += (_, _) =>
                {
                    _state.Apps.Remove(app);
                    SaveState(); RebuildIcons(); RefreshList();
                };
                row.Children.Add(del);
                list.Children.Add(row);
            }
            if (_state.Apps.Count == 0)
                list.Children.Add(new TextBlock { Text = "（空）", Opacity = 0.5, FontSize = 12 });
        }
        RefreshList();
        panel.Children.Add(new ScrollViewer { Content = list, MaxHeight = 230 });

        var addBtn = new Button { Content = "＋ 添加程序（选择 .exe）", HorizontalAlignment = HorizontalAlignment.Stretch };
        addBtn.Click += async (_, _) =>
        {
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
                {
                    Title = "选择程序",
                    AllowMultiple = true,
                    FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("程序") { Patterns = new[] { "*.exe" } } },
                });
                foreach (var f in files)
                {
                    var path = f.TryGetLocalPath(); if (string.IsNullOrEmpty(path)) continue;
                    _state.Apps.Add(new DockApp { Path = path, Label = IOPath.GetFileNameWithoutExtension(path) });
                }
                SaveState(); RebuildIcons(); RefreshList();
            }
            catch (Exception ex) { MainWindow.PushToast("Dock", $"添加失败：{ex.Message}", 4); }
        };
        panel.Children.Add(addBtn);

        var topBtn = new Button
        {
            Content = Topmost ? "取消置顶（当前：置顶）" : "设为置顶（当前：不置顶）",
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        topBtn.Click += (_, _) =>
        {
            Topmost = !Topmost;
            topBtn.Content = Topmost ? "取消置顶（当前：置顶）" : "设为置顶（当前：不置顶）";
        };
        panel.Children.Add(topBtn);

        var hint = new TextBlock
        {
            Text = $"参照 OpenDock 的 raised-cosine 悬停放大（最大 78px / 范围 120px）\n材质跟随小组件设置（当前：{SimpleWidgetWindow.Material.Name}）\n左键空白拖动 · 右键配置",
            FontSize = 11, Opacity = 0.55, TextWrapping = TextWrapping.Wrap,
        };
        panel.Children.Add(hint);

        w.Content = new ScrollViewer { Content = panel };
        w.Show(this);
    }
}
