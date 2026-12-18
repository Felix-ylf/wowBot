using System.Windows;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
using Prism.Mvvm;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Services;

namespace cn.felix.wowBot.Client.Presentation;

public sealed class DisplayPreferences(BotSettings settings, ISettingsStore store) : BindableBase
{
    public string Language => settings.DisplayLanguage;
    public string Theme => settings.DisplayTheme;
    public string LanguageBadge => Language == "en" ? "EN" : "中文";
    public bool IsChinese => Language == "zh";
    public bool IsEnglish => Language == "en";
    public bool IsLight => Theme == "light";
    public bool IsDark => Theme == "dark";
    public string ServerApiBaseUrl => settings.ServerApiBaseUrl;

    public void SaveServerApiBaseUrl(string value)
    {
        settings.ServerApiBaseUrl = value;
        RaisePropertyChanged(nameof(ServerApiBaseUrl));
        store.Save(settings);
    }

    public void Apply()
    {
        UiText.Current.Language = Language;
        var light = IsLight;
        var palette = new PaletteHelper();
        var theme = palette.GetTheme();
        theme.SetBaseTheme(light ? BaseTheme.Light : BaseTheme.Dark);
        theme.SetPrimaryColor(Color(light ? "#6B62B4" : "#A7B8FF"));
        theme.SetSecondaryColor(Color(light ? "#187857" : "#65D6C2"));
        palette.SetTheme(theme);
        var colors = light
            ? new[] { "#F4F6FC", "#FFFFFF", "#F0F3FA", "#D6DDEC", "#252B3D", "#59647B", "#737E98", "#6B62B4", "#EAE7F7", "#187857", "#966000", "#B54B61", "#ECEFF7", "#FFFFFF", "#EEF1F9" }
            : new[] { "#14161D", "#1D202A", "#171A22", "#303542", "#E7E9F1", "#A6ADBE", "#737D93", "#A7B8FF", "#2A3047", "#70D6B4", "#F0C37E", "#FFB1B7", "#161820", "#171922", "#202535" };
        var keys = new[] { "BgBrush", "PanelBrush", "InsetBrush", "PanelBorderBrush", "TextBrush", "SubTextBrush", "FaintBrush", "AccentBrush", "AccentSurfaceBrush", "SuccessBrush", "WarningBrush", "ErrorBrush", "SidebarBrush", "HeaderBrush", "ToolHeaderBrush" };
        for (var i = 0; i < keys.Length; i++)
            Application.Current.Resources[keys[i]] = new SolidColorBrush(Color(colors[i]));
    }

    public void SetLanguage(string language)
    {
        if (language is not ("zh" or "en") || language == Language) return;
        settings.DisplayLanguage = language;
        UiText.Current.Language = Language;
        RaisePropertyChanged(nameof(Language));
        RaisePropertyChanged(nameof(LanguageBadge));
        RaisePropertyChanged(nameof(IsChinese));
        RaisePropertyChanged(nameof(IsEnglish));
        store.Save(settings);
    }

    public void SetTheme(string theme)
    {
        if (theme is not ("dark" or "light") || theme == Theme) return;
        settings.DisplayTheme = theme;
        Apply();
        RaisePropertyChanged(nameof(Theme));
        RaisePropertyChanged(nameof(IsLight));
        RaisePropertyChanged(nameof(IsDark));
        store.Save(settings);
    }

    private static System.Windows.Media.Color Color(string value) => (System.Windows.Media.Color)ColorConverter.ConvertFromString(value);
}
