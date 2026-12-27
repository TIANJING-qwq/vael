using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SBtools.Controls;

/// <summary>
/// 通用页面入场动画（与「关于」页同款）：
/// 把页面拆成若干「块」（标题 / 卡片 / 列表 …），先 透明+下移，再逐块
/// ExponentialEaseOut 淡入（420ms）+ CubicEaseOut 上浮（520ms），stagger 45ms。
/// 顺带给页面里的 TabControl 挂钩 → 切换分类 Tab 时新内容同样逐块浮入。
/// （AboutView / SettingsView 自带更精细的入场，MainWindow 会跳过它们）
/// </summary>
public static class PageIntro
{
    private const int MaxBlocks = 12;
    private static int _pageVersion;
    private static int _tabVersion;

    public static void Play(Control page)
    {
        try
        {
            HookTabs(page);

            var blocks = Collect(page);
            if (blocks.Count == 0) return;

            int version = ++_pageVersion;
            for (int i = 0; i < blocks.Count; i++)
                Prep(blocks[i], i == 0 ? 10 : 14);

            _ = RevealAsync(blocks, version, isPage: true);
        }
        catch { }
    }

    // ============================================================
    // 初始态 / 展示
    // ============================================================
    private static void Prep(Control c, double y)
    {
        c.Opacity = 0;
        c.RenderTransform = TransformOperations.Parse($"translateY({y}px)");
        c.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = Visual.OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(420),
                Easing = new ExponentialEaseOut(),
            },
            new TransformOperationsTransition
            {
                Property = Visual.RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(520),
                Easing = new CubicEaseOut(),
            },
        };
    }

    private static void Show(Control c, double opacity = 1)
    {
        c.Opacity = opacity;
        c.RenderTransform = TransformOperations.Parse("translateY(0px)");
    }

    private static async Task RevealAsync(List<Control> blocks, int version, bool isPage)
    {
        try
        {
            for (int i = 0; i < blocks.Count; i++)
            {
                await Task.Delay(i == 0 ? 20 : 45);
                if (isPage ? version != _pageVersion : version != _tabVersion) return; // 已换页/又切了 Tab → 让最新那次接管
                Show(blocks[i]);
            }
        }
        catch { }
    }

    // ============================================================
    // 把页面拆成「块」
    // ============================================================
    private static List<Control> Collect(Control page)
    {
        var acc = new List<Control>();
        if (page is ContentControl cc && cc.Content is Control root)
            CollectNode(root, acc, 0);
        else
            CollectNode(page, acc, 0);
        return acc;
    }

    private static void CollectNode(Control node, List<Control> acc, int depth)
    {
        if (acc.Count >= MaxBlocks || depth > 8) return;

        // 滚动容器：展开它的内容（内容面板的每个子项都算一块）
        if (node is ScrollViewer sv && sv.Content is Control sc)
        {
            CollectNode(sc, acc, depth + 1);
            return;
        }

        // 整个 TabControl 作为一块（Tab 内部的切换动画另行处理）
        if (node is TabControl)
        {
            acc.Add(node);
            return;
        }

        if (node is Panel p)
        {
            var kids = p.Children.OfType<Control>().Where(k => k.IsVisible && k.Opacity > 0.01).ToList();
            if (kids.Count == 0) return;
            if (kids.Count == 1) { CollectNode(kids[0], acc, depth + 1); return; }

            foreach (var k in kids)
            {
                if (acc.Count >= MaxBlocks) return;
                if (k is ScrollViewer) CollectNode(k, acc, depth + 1); // 页面里嵌的滚动区也展开
                else acc.Add(k);
            }
            return;
        }

        if (node is ContentControl c2 && c2.Content is Control inner)
        {
            CollectNode(inner, acc, depth + 1);
            return;
        }

        if (node is Decorator d && d.Child is Control child)
        {
            CollectNode(child, acc, depth + 1);
            return;
        }

        acc.Add(node);
    }

    // ============================================================
    // 给 TabControl 挂「切换分类逐块浮入」
    // ============================================================
    private static void HookTabs(Control page)
    {
        try
        {
            var tabs = page.GetLogicalDescendants().OfType<TabControl>().ToList();
            if (page is TabControl self) tabs.Add(self);

            foreach (var tab in tabs)
            {
                var tc = tab;
                tc.SelectionChanged += (_, e) =>
                {
                    // 只认 TabControl 自己的切换（忽略 Tab 内 ComboBox 冒泡上来的 SelectionChanged）
                    if (!ReferenceEquals(e.Source, tc)) return;
                    if (tc.SelectedItem is TabItem ti) PlayTab(ti);
                };
            }
        }
        catch { }
    }

    private static void PlayTab(TabItem ti)
    {
        try
        {
            if (ti.Content is not Control content) return;
            var blocks = Collect(content);
            if (blocks.Count == 0) return;

            int version = ++_tabVersion;
            foreach (var b in blocks) Prep(b, 14);
            _ = RevealAsync(blocks, version, isPage: false);
        }
        catch { }
    }
}
