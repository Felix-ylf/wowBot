using System.Windows;
using System.Windows.Input;
using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Prism.Commands;
using cn.felix.wowBot.client.Services;
using cn.felix.wowBot.client.ViewModels;

namespace cn.felix.wowBot.client;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly IWindowHotkeyService _hotkeys;
    private readonly ILogger<MainWindow> _logger;
    private bool _hotkeysAttached;

    public MainWindow(MainWindowViewModel viewModel, IWindowHotkeyService hotkeys, ILogger<MainWindow> logger)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _hotkeys = hotkeys;
        _logger = logger;
        DataContext = viewModel;
        Loaded += OnLoaded;
        Closed += OnClosed;
        _viewModel.PropertyChanged += OnViewModelChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel.Initialize();
        if (_hotkeysAttached) return;
        _hotkeysAttached = true;
        _hotkeys.Attach(this);
        RegisterHotkey(0xA001, Key.F8, _viewModel.StartCommand);
        RegisterHotkey(0xA002, Key.F9, _viewModel.StopCommand);
        RegisterHotkey(0xA003, Key.F10, _viewModel.RecordSampleCommand);
    }

    private void RegisterHotkey(int id, Key key, DelegateCommand command)
    {
        if (!_hotkeys.Register(id, ModifierKeys.None, key, () =>
            {
                if (command.CanExecute()) command.Execute();
            }))
        {
            _logger.LogWarning("{Hotkey} 热键注册失败，可能已被其它程序占用", key);
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _hotkeys.Dispose();
        _viewModel.Dispose();
    }

    private IInputElement? _previousFocus;
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainWindowViewModel.IsSettingsOpen)) return;
        if (_viewModel.IsSettingsOpen)
        {
            _previousFocus = Keyboard.FocusedElement;
            Dispatcher.BeginInvoke(() => PreferencesDialog.FocusLanguage());
        }
        else Dispatcher.BeginInvoke(() => Keyboard.Focus(_previousFocus ?? SettingsButton));
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void ToggleMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
