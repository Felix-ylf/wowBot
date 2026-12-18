using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Markup;

namespace cn.felix.wowBot.Client.Presentation;

/// <summary>Bindings stay live across cached Prism pages and an open preferences dialog.</summary>
public sealed class UiText : INotifyPropertyChanged
{
    public static UiText Current { get; } = new();
    private readonly Dictionary<string, string> _english;
    private string _language = "zh";

    private UiText()
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream("WowBot.Presentation.Strings.en.json")!;
        _english = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    public string Language
    {
        get => _language;
        set
        {
            if (_language == value) return;
            _language = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        }
    }

    private string[] _hotkeys = ["F8", "F9", "F10"];
    public void SetHotkeys(string start, string stop, string record)
    {
        _hotkeys = [start, stop, record];
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    // Default shortcut names in translation keys are live placeholders.
    // One pass prevents cascading replacements when assignments are swapped.
    public string this[string key] => System.Text.RegularExpressions.Regex.Replace(
        _language == "en" && _english.TryGetValue(key, out var text) ? text : key,
        @"\bF(?:8|9|10)\b", m => _hotkeys[m.Value == "F8" ? 0 : m.Value == "F9" ? 1 : 2]);
    public static string Get(string key) => Current[key];
    public static string Format(string key, params object[] args) => string.Format(System.Globalization.CultureInfo.CurrentCulture, Get(key), args);
    public event PropertyChangedEventHandler? PropertyChanged;
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding("[" + Key.Replace("^", "^^").Replace(",", "^,").Replace("]", "^]") + "]")
        { Source = UiText.Current, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
