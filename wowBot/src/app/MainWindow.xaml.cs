using System.Windows;
using System.Windows.Input;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Extensions.Logging;
using Prism.Commands;
using cn.felix.wowBot.Client.Services;
using cn.felix.wowBot.Client.ViewModels;

namespace cn.felix.wowBot.Client;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly IWindowHotkeyService _hotkeys;
    private readonly ILogger<MainWindow> _logger;
    private bool _hotkeysAttached;
    private HwndSource? _windowSource;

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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _windowSource?.AddHook(WindowProc);
    }

    private static IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int wmGetMinMaxInfo = 0x0024;
        const uint monitorDefaultToNearest = 2;
        if (message != wmGetMinMaxInfo) return IntPtr.Zero;

        var monitor = NativeMethods.MonitorFromWindow(hwnd, monitorDefaultToNearest);
        var info = new NativeMethods.MONITORINFO { Size = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;

        // A borderless window must maximize to the monitor's work area, not behind
        // the taskbar. These coordinates are native pixels, including on mixed-DPI monitors.
        var bounds = Marshal.PtrToStructure<NativeMethods.MINMAXINFO>(lParam);
        bounds.MaxPosition.X = info.Work.Left - info.Monitor.Left;
        bounds.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
        bounds.MaxSize.X = info.Work.Right - info.Work.Left;
        bounds.MaxSize.Y = info.Work.Bottom - info.Work.Top;
        Marshal.StructureToPtr(bounds, lParam, false);
        handled = true;
        return IntPtr.Zero;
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
        _windowSource?.RemoveHook(WindowProc);
        _windowSource = null;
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
