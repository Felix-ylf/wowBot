using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace cn.felix.wowBot.Client.Models;

/// <summary>界面绑定配置；语言和主题保存到根目录 settings.json，钓鱼参数与快捷键保存到 AutoFishing/settings.json。</summary>
public sealed class BotSettings : INotifyPropertyChanged
{
    public string StartHotkey { get; set; } = "F8";
    public string StopHotkey { get; set; } = "F9";
    public string RecordHotkey { get; set; } = "F10";

    private string _castKey = "1";
    private string _interactKey = "F";
    private int _biteTimeoutSeconds = 35;
    private double _audioMatchThreshold = 0.50;
    private int _maxFish;
    private string _displayLanguage = "zh";
    private string _displayTheme = "dark";
    private string _serverApiBaseUrl = "";

    public string ServerApiBaseUrl
    {
        get => _serverApiBaseUrl;
        set => Set(ref _serverApiBaseUrl, value?.Trim().TrimEnd('/') ?? "");
    }

    public string DisplayLanguage
    {
        get => _displayLanguage;
        set => Set(ref _displayLanguage, value == "en" ? "en" : "zh");
    }

    public string DisplayTheme
    {
        get => _displayTheme;
        set => Set(ref _displayTheme, value == "light" ? "light" : "dark");
    }

    /// <summary>抛竿按键，例如 "1"、"F1"、"NumPad1"。</summary>
    public string CastKey
    {
        get => _castKey;
        set => Set(ref _castKey, value);
    }

    /// <summary>游戏内的互动按键，例如 "F"、"E"。</summary>
    public string InteractKey
    {
        get => _interactKey;
        set => Set(ref _interactKey, value);
    }

    /// <summary>等待咬钩超时（秒），超时后重新抛竿。</summary>
    public int BiteTimeoutSeconds
    {
        get => _biteTimeoutSeconds;
        set => Set(ref _biteTimeoutSeconds, Math.Clamp(value, 5, 300));
    }

    /// <summary>声音指纹匹配阈值（0~1，越大越严格）。超过 0.9 基本不可能命中，这里直接封顶。</summary>
    public double AudioMatchThreshold
    {
        get => _audioMatchThreshold;
        set => Set(ref _audioMatchThreshold, Math.Clamp(value, 0.3, 0.9));
    }

    /// <summary>钓满多少条自动停止，0 表示不限制。</summary>
    public int MaxFish
    {
        get => _maxFish;
        set => Set(ref _maxFish, Math.Max(0, value));
    }

    public void ApplyFishingParameters(FishingParameterDefaults defaults)
    {
        defaults.Validate();
        CastKey = defaults.CastKey!;
        InteractKey = defaults.InteractKey!;
        AudioMatchThreshold = defaults.AudioMatchThreshold!.Value;
        BiteTimeoutSeconds = defaults.BiteTimeoutSeconds!.Value;
        MaxFish = defaults.MaxFish!.Value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
