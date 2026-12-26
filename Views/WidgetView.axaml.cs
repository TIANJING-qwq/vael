using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using SBtools.Services;

namespace SBtools.Views;

/// <summary>
/// 小组件画廊（v2 重写）：按分类的卡片网格 + 材质胶囊。
/// 交互：点一下开启、再点关闭；悬浮轻抬；右上角状态点（亮=已开启）。
/// 数据层（SimpleWidgetWindow / DockWindow 会话恢复）保持不变。
/// </summary>
public partial class WidgetView : UserControl
{
    // 组件目录：(key, Segoe Fluent 字形, 名称, 说明, 分类)
    private static readonly (string Key, string Glyph, string Name, string Desc, string Cat)[] Catalog =
    {
        ("clock",     "\uE823", "数字时钟",   "时:分:秒 · 日期星期",      "时间"),
        ("gaokao",    "\uE787", "高考倒计时", "按天倒计时，可改目标",      "时间"),
        ("countdown", "\uE91F", "自定义倒计时", "目标日期 / 时间提醒",     "时间"),
        ("pomodoro",  "\uE91F", "番茄钟",     "25 分钟专注 + 休息",       "时间"),
        ("rest",      "\uE823", "休息提醒",   "每 20 分钟提醒喝水",       "时间"),

        ("perf",      "\uE70F", "性能监控",   "CPU · 内存 · 网速",         "系统"),
        ("battery",   "\uE83F", "电池",       "电量 + 充电状态",           "系统"),
        ("disk",      "\uE74E", "磁盘余量",   "C 盘剩余空间",              "系统"),
        ("memwatch",  "\uE999", "内存曲线",   "60 秒内存占用曲线",          "系统"),

        ("dice",      "\uE8FD", "骰子",       "点击投掷，可改面数",         "趣味"),
        ("coin",      "\uE8EC", "抛硬币",     "点击上抛旋转",              "趣味"),
        ("quote",     "\uE8BD", "一言卡片",   "点击换一句",                "趣味"),
        ("gallery",   "\uE91B", "随机梗图",   "点击换图 · 中键上一张",      "趣味"),

        ("calc",      "\uE8EF", "计算器",     "按键式计算",                "工具"),
        ("roll",      "\uE716", "随机点名",   "老虎机式抽取",              "工具"),
        ("question",  "\uE8A5", "随机题号",   "1~N 随机抽号",              "工具"),
        ("dock",      "\uE718", "Aqua Dock",  "macOS 风程序坞",            "工具"),
    };

    private static readonly string[] CategoryOrder = { "时间", "系统", "趣味", "工具" };

    private readonly Dictionary<string, Border> _cards = new();
    private readonly Dictionary<string, Ellipse> _dots = new();
    private readonly Dictionary<string, Button> _chips = new();
    private DispatcherTimer? _stateTimer;
    private System.Timers.Timer? _restTimer;

    private static readonly IBrush DotOn = new SolidColorBrush(Color.Parse("#4CC2FF"));
    private static readonly IBrush DotOff = new SolidColorBrush(Color.Parse("#33FFFFFF"));
    private static readonly IBrush GlyphBg = new SolidColorBrush(Color.Parse("#1E5AABFF"));
    private static readonly FontFamily GlyphFont = new("Segoe Fluent Icons,Segoe MDL2 Assets");

    // ===== 插件注册的卡片（静态注册表，页面每次重建都重新挂载） =====
    private static readonly List<(string PluginId, string Title, string Desc, string Icon, Action Click)> _pluginCards = new();

    public static void RegisterPluginCard(string pluginId, string title, string desc, string icon, Action onClick)
        => Dispatcher.UIThread.Post(() =>
        {
            _pluginCards.RemoveAll(c => c.PluginId == pluginId && c.Title == title); // 去重
            _pluginCards.Add((pluginId, title, desc, icon, onClick));
        });

    public static void UnregisterPluginCards(string pluginId)
        => _pluginCards.RemoveAll(c => c.PluginId == pluginId);

    private static bool IsLeftLike(PointerEventArgs e) =>
        e.GetCurrentPoint(null).Properties.IsLeftButtonPressed ||
        e.Pointer.Type is PointerType.Touch or PointerType.Pen;

    public WidgetView()
    {
        InitializeComponent();

        BuildMaterialChips();
        BuildSections();

        _stateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _stateTimer.Tick += (_, _) => RefreshStates();
        AttachedToVisualTree += (_, _) => { _stateTimer?.Start(); RefreshStates(); };
        DetachedFromVisualTree += (_, _) => _stateTimer?.Stop();
    }

    // ============================================================
    // 材质胶囊
    // ============================================================
    private void BuildMaterialChips()
    {
        MaterialPanel.Children.Clear();
        _chips.Clear();
        foreach (var m in SimpleWidgetWindow.Materials)
        {
            var b = new Button { Content = m.Name, Classes = { "chip" } };
            b.Click += (_, _) =>
            {
                SimpleWidgetWindow.Material = m;
                UpdateChips();
                MainWindow.PushToast("材质", $"已切换：{m.Name}", 2);
            };
            _chips[m.Name] = b;
            MaterialPanel.Children.Add(b);
        }
        UpdateChips();
    }

    private void UpdateChips()
    {
        var cur = SimpleWidgetWindow.Material.Name;
        foreach (var kv in _chips)
            kv.Value.Classes.Set("on", kv.Key == cur);
    }

    // ============================================================
    // 卡片构建
    // ============================================================
    private void BuildSections()
    {
        SectionsPanel.Children.Clear();
        _cards.Clear();
        _dots.Clear();

        foreach (var cat in CategoryOrder)
        {
            var items = Catalog.Where(c => c.Cat == cat).ToList();
            if (items.Count == 0) continue;

            SectionsPanel.Children.Add(new TextBlock
            {
                Text = cat,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Opacity = 0.5,
                Margin = new Thickness(2, 8, 0, 4),
            });

            var wrap = new WrapPanel();
            foreach (var it in items)
                wrap.Children.Add(BuildCard(it.Key, it.Glyph, it.Name, it.Desc, null));
            SectionsPanel.Children.Add(wrap);
        }

        // 插件注册的小组件卡片
        if (_pluginCards.Count > 0)
        {
            SectionsPanel.Children.Add(new TextBlock
            {
                Text = "插件",
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Opacity = 0.5,
                Margin = new Thickness(2, 8, 0, 4),
            });
            var wrap = new WrapPanel();
            foreach (var p in _pluginCards)
            {
                var glyph = string.IsNullOrEmpty(p.Icon) ? "\uE7B8" : p.Icon;
                wrap.Children.Add(BuildCard("plugin:" + p.PluginId + ":" + p.Title, glyph, p.Title, p.Desc, p.Click, false));
            }
            SectionsPanel.Children.Add(wrap);
        }

        RefreshStates();
    }

    private Border BuildCard(string key, string glyph, string name, string desc, Action? onClick, bool trackState = true)
    {
        var iconText = new TextBlock
        {
            Text = glyph,
            FontSize = 19,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            FontFamily = GlyphFont,
            Opacity = 0.92,
        };
        var iconBox = new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(10),
            Background = GlyphBg,
            Child = iconText,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };

        var textCol = new StackPanel { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Spacing = 2 };
        textCol.Children.Add(new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        textCol.Children.Add(new TextBlock { Text = desc, FontSize = 10.5, Opacity = 0.5, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(iconBox, 0);
        Grid.SetColumn(textCol, 1);
        grid.Children.Add(iconBox);
        grid.Children.Add(textCol);

        var card = new Border { Classes = { "wcard" }, Tag = key, Child = grid };

        if (trackState)
        {
            var dot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = DotOff,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            };
            Grid.SetColumnSpan(dot, 2);
            grid.Children.Add(dot);
            _cards[key] = card;
            _dots[key] = dot;
        }

        card.PointerPressed += (_, e) =>
        {
            if (!IsLeftLike(e)) return;
            e.Handled = true;
            if (onClick != null) onClick();
            else ToggleWidget(key);
        };

        return card;
    }

    // ============================================================
    // 状态刷新（右上角小圆点：亮 = 已开启；卡片描边高亮）
    // ============================================================
    private void RefreshStates()
    {
        try
        {
            foreach (var kv in _cards)
            {
                bool open = IsOpen(kv.Key);
                kv.Value.Classes.Set("active", open);
                if (_dots.TryGetValue(kv.Key, out var d)) d.Fill = open ? DotOn : DotOff;
            }
        }
        catch { }
    }

    private bool IsOpen(string key)
    {
        if (key == "dock") return DockWindow.Instance != null;
        if (TargetOf(key) is { } t) return SimpleWidgetWindow.FindOpen(t.Kind, t.Title) != null;
        return false;
    }

    // ============================================================
    // 开关（与旧逻辑一致）
    // ============================================================
    /// <summary>卡片 key → 对应窗口的 Kind+标题（与创建时一致，才能和会话恢复出来的窗对上）</summary>
    private static (SimpleWidgetWindow.Kind Kind, string Title)? TargetOf(string key) => key switch
    {
        "perf" => (SimpleWidgetWindow.Kind.Perf, "性能监控"),
        "clock" => (SimpleWidgetWindow.Kind.Clock, "时钟"),
        "gaokao" => (SimpleWidgetWindow.Kind.Countdown, "高考倒计时"),
        "countdown" => (SimpleWidgetWindow.Kind.Countdown, "倒计时"),
        "gallery" => (SimpleWidgetWindow.Kind.Gallery, "随机梗图"),
        "dice" => (SimpleWidgetWindow.Kind.Dice, "骰子"),
        "coin" => (SimpleWidgetWindow.Kind.Coin, "抛硬币"),
        "quote" => (SimpleWidgetWindow.Kind.Quote, "一言"),
        "roll" => (SimpleWidgetWindow.Kind.Roll, "随机点名"),
        "question" => (SimpleWidgetWindow.Kind.Roll, "随机题号"),
        "pomodoro" => (SimpleWidgetWindow.Kind.Pomodoro, "番茄钟"),
        "calc" => (SimpleWidgetWindow.Kind.Calc, "计算器"),
        "battery" => (SimpleWidgetWindow.Kind.Battery, "电池"),
        "disk" => (SimpleWidgetWindow.Kind.Battery, "C 盘"),
        "rest" => (SimpleWidgetWindow.Kind.Quote, "休息提醒"),
        "memwatch" => (SimpleWidgetWindow.Kind.Battery, "内存占用"),
        _ => null,
    };

    private void ToggleWidget(string key)
    {
        try
        {
            if (key == "dock")
            {
                if (DockWindow.Instance != null) DockWindow.Instance.Close();
                else DockWindow.ShowOrCreate();
                RefreshStates();
                return;
            }

            if (TargetOf(key) is { } t && SimpleWidgetWindow.FindOpen(t.Kind, t.Title) is { } exist)
            {
                exist.Close();
                if (key == "rest") StopRestTimer();
                RefreshStates();
                return;
            }

            Window w = key switch
            {
                "perf" => New(SimpleWidgetWindow.Kind.Perf, "性能监控"),
                "clock" => New(SimpleWidgetWindow.Kind.Clock, "时钟"),
                "gaokao" => New(SimpleWidgetWindow.Kind.Countdown, "高考倒计时",
                    c => { var dt = new DateTime(DateTime.Now.Year, 6, 7); if (DateTime.Now > dt) dt = dt.AddYears(1); c.Target = dt; }),
                "countdown" => New(SimpleWidgetWindow.Kind.Countdown, "倒计时", c => c.Target = DateTime.Now.AddDays(30)),
                "gallery" => New(SimpleWidgetWindow.Kind.Gallery, "随机梗图"),
                "dice" => New(SimpleWidgetWindow.Kind.Dice, "骰子", c => c.DiceFaces = 6),
                "coin" => New(SimpleWidgetWindow.Kind.Coin, "抛硬币"),
                "quote" => New(SimpleWidgetWindow.Kind.Quote, "一言"),
                "roll" => New(SimpleWidgetWindow.Kind.Roll, "随机点名", c => c.Range = 45),
                "question" => New(SimpleWidgetWindow.Kind.Roll, "随机题号", c => c.Range = 100),
                "pomodoro" => New(SimpleWidgetWindow.Kind.Pomodoro, "番茄钟", c => c.PomoMinutes = 25),
                "calc" => New(SimpleWidgetWindow.Kind.Calc, "计算器"),
                "battery" => New(SimpleWidgetWindow.Kind.Battery, "电池"),
                "disk" => NewDiskWidget(),
                "rest" => StartRestReminder(),
                "memwatch" => New(SimpleWidgetWindow.Kind.Battery, "内存占用"), // 复用布局
                _ => throw new ArgumentException(key),
            };

            RefreshStates();
        }
        catch (Exception ex)
        {
            LogService.Log($"小组件[{key}]打开失败: {ex.Message}", "小组件");
            MainWindow.PushToast("错误", $"小组件打开失败：{ex.Message}", 4);
        }
    }

    private SimpleWidgetWindow New(SimpleWidgetWindow.Kind k, string title, Action<SimpleWidgetWindow.Config>? setup = null)
    {
        var cfg = new SimpleWidgetWindow.Config { Title = title };
        setup?.Invoke(cfg);
        var w = new SimpleWidgetWindow(k, cfg);
        w.Show();
        return w;
    }

    private SimpleWidgetWindow NewDiskWidget()
    {
        var cfg = new SimpleWidgetWindow.Config { Title = "C 盘" };
        var w = new SimpleWidgetWindow(SimpleWidgetWindow.Kind.Battery, cfg); // 借电池窗结构
        w.Show();
        return w;
    }

    private SimpleWidgetWindow StartRestReminder()
    {
        StopRestTimer();
        var w = New(SimpleWidgetWindow.Kind.Quote, "休息提醒");
        _restTimer = new System.Timers.Timer(20 * 60_000) { AutoReset = true };
        int n = 0;
        _restTimer.Elapsed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            n++;
            MainWindow.PushToast("休息提醒", $"已专注 {20 * n} 分钟，喝水休息一下眼睛！", 8);
        });
        _restTimer.Start();
        w.Closed += (_, _) => StopRestTimer(); // 关窗即停，不再后台空转弹提醒
        return w;
    }

    private void StopRestTimer()
    {
        try { _restTimer?.Stop(); _restTimer?.Dispose(); } catch { }
        _restTimer = null;
    }
}
