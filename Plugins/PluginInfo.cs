using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SBtools.Plugins;

public class PluginInfo : INotifyPropertyChanged
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string DllPath { get; set; } = "";
    public string? ErrorMessage { get; set; }

    private bool _isLoaded;
    private bool _isBuiltIn;

    public bool IsLoaded
    {
        get => _isLoaded;
        set
        {
            _isLoaded = value;
            OnPropertyChanged(nameof(IsLoaded));
            OnPropertyChanged(nameof(ShowLoadedBadge));
            OnPropertyChanged(nameof(ShowFailedBadge));
            OnPropertyChanged(nameof(ShowDisabledBadge));
            OnPropertyChanged(nameof(ShowEnableButton));
        }
    }

    /// <summary>是否为内置插件（不可禁用）</summary>
    public bool IsBuiltIn
    {
        get => _isBuiltIn;
        set
        {
            _isBuiltIn = value;
            OnPropertyChanged(nameof(IsBuiltIn));
            OnPropertyChanged(nameof(ShowLoadedBadge));
            OnPropertyChanged(nameof(ShowFailedBadge));
            OnPropertyChanged(nameof(ShowDisabledBadge));
            OnPropertyChanged(nameof(ShowEnableButton));
            OnPropertyChanged(nameof(ShowBuiltInBadge));
        }
    }

    // ============================================================
    // 显示用计算属性（避免 XAML 复杂绑定）
    // ============================================================
    public bool ShowLoadedBadge => _isLoaded && !_isBuiltIn;
    /// <summary>加载失败（有错误信息）才显示「失败」；用户主动禁用不算失败</summary>
    public bool ShowFailedBadge => !_isLoaded && !_isBuiltIn && !string.IsNullOrEmpty(ErrorMessage);
    /// <summary>被用户禁用（没报错）→ 灰色「已禁用」</summary>
    public bool ShowDisabledBadge => !_isLoaded && !_isBuiltIn && string.IsNullOrEmpty(ErrorMessage);
    /// <summary>未加载的非内置插件都显示「启用」按钮</summary>
    public bool ShowEnableButton => !_isLoaded && !_isBuiltIn;
    public bool ShowBuiltInBadge => _isBuiltIn;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}