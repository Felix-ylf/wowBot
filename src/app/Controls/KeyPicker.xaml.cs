using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using cn.felix.wowBot.Client.Presentation;
using cn.felix.wowBot.Client.Services;

namespace cn.felix.wowBot.Client.Controls;

public partial class KeyPicker : UserControl
{
    public static readonly DependencyProperty SelectedKeyProperty = DependencyProperty.Register(
        nameof(SelectedKey), typeof(string), typeof(KeyPicker), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(KeyPicker), new PropertyMetadata(""));
    public string SelectedKey { get => (string)GetValue(SelectedKeyProperty); set => SetValue(SelectedKeyProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public bool IsShortcut { get; set; }
    public IEnumerable<string> UnavailableKeys { get; set; } = [];
    public event EventHandler? Opening;

    public KeyPicker()
    {
        InitializeComponent();
        Unloaded += (_, _) => KeyboardPopup.IsOpen = false;
        IsEnabledChanged += (_, _) => { if (!IsEnabled) KeyboardPopup.IsOpen = false; };
    }

    private void OpenKeyboard(object sender, RoutedEventArgs e)
    {
        if (KeyboardPopup.IsOpen) { KeyboardPopup.IsOpen = false; return; }
        Opening?.Invoke(this, EventArgs.Empty);
        KeyRows.Children.Clear();
        AddRow(Enumerable.Range(1, 12).Select(n => $"F{n}"));
        var extended = new Expander { Header = UiText.Get("更多功能键"), Margin = new Thickness(0, 2, 0, 6) };
        extended.SetResourceReference(ForegroundProperty, "SubTextBrush");
        extended.Content = CreateRow(Enumerable.Range(13, 12).Select(n => $"F{n}"));
        KeyRows.Children.Add(extended);
        AddRow("1234567890".Select(c => c.ToString()));
        AddRow("QWERTYUIOP".Select(c => c.ToString()));
        AddRow("ASDFGHJKL".Select(c => c.ToString()));
        AddRow("ZXCVBNM".Select(c => c.ToString()));
        AddRow(["Space"]);
        var caption = new TextBlock { Text = UiText.Get("小键盘"), Margin = new Thickness(0, 8, 0, 4) };
        caption.SetResourceReference(StyleProperty, "FineText");
        KeyRows.Children.Add(caption);
        AddRow(Enumerable.Range(0, 10).Select(n => $"NumPad{n}"));
        KeyboardPopup.IsOpen = true;
    }

    private void AddRow(IEnumerable<string> keys) => KeyRows.Children.Add(CreateRow(keys));

    private WrapPanel CreateRow(IEnumerable<string> keys)
    {
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var key in keys)
        {
            var available = KeyChoices.IsAvailable(key, IsShortcut, UnavailableKeys);
            var button = new Button
            {
                Content = key.StartsWith("NumPad") ? key[6..] : key == "Space" ? UiText.Get("空格") : key,
                Width = key == "Space" ? 224 : 35, Height = 32, Padding = new Thickness(0),
                Margin = new Thickness(2), FontSize = 11, IsEnabled = available,
                Opacity = available ? 1 : 0.35,
                ToolTip = available ? key : UiText.Get("此按键已被使用或不可用于该操作")
            };
            AutomationProperties.SetName(button, key);
            if (InputService.TryGetVirtualKey(key, out var code)
                && InputService.TryGetVirtualKey(SelectedKey, out var selected) && code == selected)
            {
                button.SetResourceReference(BackgroundProperty, "AccentSurfaceBrush");
                button.SetResourceReference(BorderBrushProperty, "AccentBrush");
            }
            button.Click += (_, _) =>
            {
                if (!IsEnabled || !KeyChoices.IsAvailable(key, IsShortcut, UnavailableKeys)) return;
                SetCurrentValue(SelectedKeyProperty, key);
                // The source can reject a key (for example, Windows reports it occupied).
                // Reflect the accepted value immediately instead of leaving a stale selection.
                GetBindingExpression(SelectedKeyProperty)?.UpdateTarget();
                KeyboardPopup.IsOpen = false;
                OpenButton.Focus();
            };
            row.Children.Add(button);
        }
        return row;
    }

    private void CloseKeyboard(object sender, RoutedEventArgs e) => KeyboardPopup.IsOpen = false;
    private void OnPopupKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        KeyboardPopup.IsOpen = false;
        OpenButton.Focus();
        e.Handled = true;
    }
}
