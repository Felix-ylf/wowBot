using cn.felix.wowBot.Client.Controls;
using cn.felix.wowBot.Client.ViewModels;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace cn.felix.wowBot.Client.Views;

public partial class RunView : UserControl
{
    private INotifyCollectionChanged? _logs;

    public RunView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnKeyPickerOpening(object? sender, EventArgs e)
    {
        if (sender is not KeyPicker picker || DataContext is not RunViewModel vm) return;
        var settings = vm.Session.Settings;
        var choices = new Dictionary<string, string>
        {
            ["Cast"] = settings.CastKey, ["Interact"] = settings.InteractKey,
            ["Start"] = vm.StartHotkey, ["Stop"] = vm.StopHotkey, ["Record"] = vm.RecordHotkey
        };
        var unavailable = choices.Where(entry => entry.Key != (string)picker.Tag).Select(entry => entry.Value).ToList();
        picker.UnavailableKeys = unavailable;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_logs is not null) return;
        _logs = LogList.ItemsSource as INotifyCollectionChanged;
        if (_logs is not null) _logs.CollectionChanged += OnLogsChanged;
        ScrollToLatest();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_logs is not null) _logs.CollectionChanged -= OnLogsChanged;
        _logs = null;
    }

    private void OnLogsChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScrollToLatest();

    // Keep automatic log scrolling inside its own list instead of moving the whole workspace.
    private void OnLogBringIntoView(object sender, RequestBringIntoViewEventArgs e) => e.Handled = true;

    private void ScrollToLatest()
    {
        if (LogList.Items.Count > 0) LogList.ScrollIntoView(LogList.Items[^1]);
    }
}
