using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.VisualTree;
using SBtools.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SBtools.Services;

/// <summary>
/// 全局多语言（简体中文 / English）。
/// 词典：Assets/i18n/en.json（key = 界面里的中文原文，value = 英文）。
///  - XAML 静态文本：页面加载 / 切换语言时遍历视觉树，把 TextBlock.Text、Button.Content 等按词典替换；
///  - 代码里可用 Loc.T("中文") 取当前语言文案。
/// 切换语言后由 MainWindow 重新应用并重建当前页面。
/// </summary>
public static class LocalizationService
{
    public const string Chinese = "zh-CN";
    public const string English = "en-US";

    public static readonly (string Code, string Name)[] Languages =
    {
        (Chinese, "简体中文"),
        (English, "English"),
    };

    private static Dictionary<string, string>? _en;
    private static Dictionary<string, string>? _enRev;
    private static readonly object _lock = new();

    public static string Current => ConfigManager.Instance.UiLanguage;
    public static bool IsEnglish => Current.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    /// <summary>语言切换完成（MainWindow 订阅后重刷界面）</summary>
    public static event Action? LanguageChanged;

    public static void SetLanguage(string code)
    {
        if (string.IsNullOrEmpty(code)) code = Chinese;
        if (!code.StartsWith("en", StringComparison.OrdinalIgnoreCase)) code = Chinese;
        if (ConfigManager.Instance.UiLanguage == code) return;
        ConfigManager.Instance.UiLanguage = code;
        LogService.Log($"界面语言已切换为: {code}", "多语");
        try { LanguageChanged?.Invoke(); } catch { }
    }

    /// <summary>取当前语言的文案（中文原文 → 英文；没有译文就原样返回）</summary>
    public static string T(string zh)
    {
        if (string.IsNullOrEmpty(zh) || !IsEnglish) return zh;
        EnsureLoaded();
        return _en != null && _en.TryGetValue(zh, out var en) && !string.IsNullOrWhiteSpace(en) ? en : zh;
    }

    private static void EnsureLoaded()
    {
        if (_en != null) return;
        lock (_lock)
        {
            if (_en != null) return;
            var map = new Dictionary<string, string>();
            var rev = new Dictionary<string, string>();
            try
            {
                using var s = AssetLoader.Open(new Uri("avares://SBtools/Assets/i18n/en.json"));
                using var sr = new StreamReader(s, Encoding.UTF8);
                var json = sr.ReadToEnd();
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (parsed != null)
                {
                    foreach (var kv in parsed)
                    {
                        if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                            map[kv.Key] = kv.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                LogService.Log($"加载语言词典失败: {ex.Message}", "多语");
            }
            foreach (var kv in map)
                if (!rev.ContainsKey(kv.Value)) rev[kv.Value] = kv.Key;
            _en = map;
            _enRev = rev;
            LogService.Log($"语言词典已加载: {map.Count} 条", "多语");
        }
    }

    private static string Map(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        EnsureLoaded();
        if (IsEnglish)
            return _en != null && _en.TryGetValue(text, out var en) && !string.IsNullOrWhiteSpace(en) ? en : text;
        // 切回中文：英文译文 → 中文原文
        return _enRev != null && _enRev.TryGetValue(text, out var zh) ? zh : text;
    }

    /// <summary>把一棵视觉树里的文本按当前语言翻译（可重复调用，幂等）</summary>
    public static void ApplyTo(Visual? root)
    {
        if (root == null) return;
        try
        {
            EnsureLoaded();
            foreach (var v in root.GetVisualDescendants())
            {
                switch (v)
                {
                    case TextBlock tb when !string.IsNullOrEmpty(tb.Text):
                        Translated(tb.Text, s => tb.Text = s);
                        break;
                    case ContentControl cc when cc.Content is string cs && !string.IsNullOrEmpty(cs):
                        Translated(cs, s => cc.Content = s);
                        break;
                    case TabItem ti when ti.Header is string th && !string.IsNullOrEmpty(th):
                        Translated(th, s => ti.Header = s);
                        break;
                    case MenuItem mi when mi.Header is string mh && !string.IsNullOrEmpty(mh):
                        Translated(mh, s => mi.Header = s);
                        break;
                    case TextBox tbx when tbx.Watermark is string wm && !string.IsNullOrEmpty(wm):
                        Translated(wm, s => tbx.Watermark = s);
                        break;
                    case Window w when !string.IsNullOrEmpty(w.Title):
                        Translated(w.Title, s => w.Title = s);
                        break;
                }
            }
        }
        catch (Exception ex) { LogService.Log($"应用多语失败: {ex.Message}", "多语"); }
    }

    private static void Translated(string current, Action<string> setter)
    {
        var next = Map(current);
        if (!ReferenceEquals(next, current) && next != current) setter(next);
    }
}
