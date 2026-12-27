using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SBtools.Services;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SBtools.Views;

public partial class FeaturesView : UserControl
{
    private string? _mountedDriveLetter;
    private int _dailyQuoteIndex = -1;

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        LoadRandomImage();
        _ = LoadHomeChangelogAsync();
    }

    // ============================================================
    // 本次更新卡片：跟随 GitHub Releases 最新版（离线保持内置文案）
    // ============================================================
    private static bool _changelogFetched;

    private async Task LoadHomeChangelogAsync()
    {
        if (_changelogFetched) return;
        _changelogFetched = true;
        try
        {
            var releases = await UpdateService.Instance.GetOnlineChangelogAsync(1);
            if (releases.Count == 0) return;
            var (tag, body) = releases[0];
            UpdateCardTitle.Text = $"本次更新 v{tag}";
            if (!string.IsNullOrWhiteSpace(body))
                UpdateCardBody.Text = body;
        }
        catch { /* 离线：保持 XAML 内置文案 */ }
    }

    // ============================================================
    // 梗图合集（功能页卡片入口 + 主页随机一图）
    // ============================================================
    private void GalleryTile_Click(object? sender, RoutedEventArgs e) => MainWindow.ShowGallery();

    private void WidgetTile_Click(object? sender, RoutedEventArgs e)
        => MainWindow.ShowWidgetPage();

    private void LoadRandomImage()
    {
        try
        {
            if (!GalleryService.HasCache || RandomImage.Source != null) return;

            var dir = GalleryService.CacheDir;
            var files = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);
            var imgs = Array.FindAll(files, f =>
                f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase));
            if (imgs.Length == 0) return;

            var pick = imgs[Random.Shared.Next(imgs.Length)];
            RandomImage.Source = new Avalonia.Media.Imaging.Bitmap(pick);
        }
        catch (Exception ex)
        {
            LogService.Log($"主页随机图加载失败: {ex.Message}", "功能");
        }
    }

    private static readonly string[] _dailyQuotes =
    {
        "行到水穷处，坐看云起时。",
        "日拱一卒，功不唐捐。",
        "路虽远，行则将至；事虽难，做则必成。",
        "不积跬步，无以至千里。",
        "凡是过往，皆为序章。",
        "山不让尘，川不辞盈。",
        "追风赶月莫停留，平芜尽处是春山。",
        "心之所向，素履以往。",
        "星光不负赶路人。",
        "保持热爱，奔赴山海。",
        "博观而约取，厚积而薄发。",
        "长风破浪会有时，直挂云帆济沧海。",
        "人生如逆旅，我亦是行人。",
        "努力尽今夕，少年犹可夸。",
        "道阻且长，行则将至。",
    };

    public FeaturesView()
    {
        InitializeComponent();
        LoadDailyQuote();
        try
        {
            var v = typeof(FeaturesView).Assembly.GetName().Version;
            if (v != null) HeaderVersionText.Text = $"v{v.Major}.{v.Minor}.{v.Build}";
        }
        catch { }
    }

    private void LoadDailyQuote()
    {
        try
        {
            if (_dailyQuoteIndex < 0)
                _dailyQuoteIndex = DateTime.Now.DayOfYear % _dailyQuotes.Length;
            DailyQuoteText.Text = _dailyQuotes[_dailyQuoteIndex];
        }
        catch { }
    }

    private void DailyQuoteCard_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            _dailyQuoteIndex = (_dailyQuoteIndex + 1) % _dailyQuotes.Length;
            DailyQuoteText.Text = _dailyQuotes[_dailyQuoteIndex];
        }
        catch { }
    }

    private void PlayCctvButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            MainWindow.PlayCctv();
        }
        catch (Exception ex)
        {
            LogService.Log($"播放 CCTV 异常: {ex.Message}", "播放");
        }
    }

    private void NetworkTile_Click(object? sender, RoutedEventArgs e)
        => MainWindow.NavigateTo("network");

    /// <summary>Windows 11 绕过配置要求升级 → 独立页面（走标准返回箭头 + 全局入场动画）</summary>
    private void Win11Tile_Click(object? sender, RoutedEventArgs e)
        => MainWindow.ShowWin11Page();
}
