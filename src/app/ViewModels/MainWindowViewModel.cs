using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.Logging;
using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Navigation.Regions;
using cn.felix.wowBot.Client.Events;
using cn.felix.wowBot.Client.Navigation;
using cn.felix.wowBot.Client.Services;
using cn.felix.wowBot.Client.Presentation;
using cn.felix.wowBot.Client.Views;
using cn.felix.wowBot.Client.Models;
using System.Windows;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class MainWindowViewModel : BindableBase, IDisposable
{
    private readonly IRegionManager _regions;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly SubscriptionToken _notificationSubscription;
    private readonly SubscriptionToken _navigationSubscription;
    private bool _initialized;
    private int _selectedPageIndex = 2;
    private int _pageBeforeSettings = 2;
    private readonly AuthenticationClient _authentication;
    private string? _loggedInUserName;

    public MainWindowViewModel(BotSession session, IRegionManager regions, IEventAggregator events,
        ILogger<MainWindowViewModel> logger, DisplayPreferences preferences, AuthenticationClient authentication, ToolCatalog toolCatalog)
    {
        Session = session;
        UiText.Current.SetHotkeys(session.Settings.StartHotkey, session.Settings.StopHotkey, session.Settings.RecordHotkey);
        _regions = regions;
        _logger = logger;
        Preferences = preferences;
        _authentication = authentication;
        _authentication.LoginChanged += OnLoginChanged;
        Tools = toolCatalog.Tools;
        foreach (var tool in Tools)
            tool.Command = new DelegateCommand(() => SelectedPageIndex = tool.NavigationIndex);
        preferences.Apply();
        _notificationSubscription = events.GetEvent<NotificationEvent>()
            .Subscribe(message => Notifications.Enqueue(message));
        _navigationSubscription = events.GetEvent<NavigateEvent>().Subscribe(index => SelectedPageIndex = index);
        StartCommand = new DelegateCommand(session.StartBot, () => !Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        StopCommand = new DelegateCommand(session.StopBot, () => Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        RecordSampleCommand = new DelegateCommand(session.RecordSample, () => !Session.IsRunning).ObservesProperty(() => Session.IsRunning);
        OpenToolboxCommand = new DelegateCommand(() => SelectedPageIndex = 2);
        OpenFishingCommand = new DelegateCommand(() => SelectedPageIndex = 0);
        OpenAudioCommand = new DelegateCommand(() => SelectedPageIndex = 1);
        OpenAuctionsCommand = new DelegateCommand(() => SelectedPageIndex = 3);
        OpenDataFolderCommand = new DelegateCommand(session.OpenDataFolder);
        OpenSettingsCommand = new DelegateCommand(() =>
        {
            if (!IsSettingsOpen) _pageBeforeSettings = SelectedPageIndex;
            SelectedPageIndex = 4;
        });
        CloseSettingsCommand = new DelegateCommand(() => SelectedPageIndex = _pageBeforeSettings, () => IsSettingsOpen)
            .ObservesProperty(() => SelectedPageIndex);
        SetLanguageCommand = new DelegateCommand<string>(preferences.SetLanguage);
        SetThemeCommand = new DelegateCommand<string>(preferences.SetTheme);
        LoginCommand = new DelegateCommand(async () => await LoginAsync(), () => !IsLoggedIn);
        LogoutCommand = new DelegateCommand(async () => await LogoutAsync(), () => IsLoggedIn);
    }

    public BotSession Session { get; }
    public IList<ToolDefinition> Tools { get; }
    public SnackbarMessageQueue Notifications { get; } = new(TimeSpan.FromSeconds(3));
    public DelegateCommand StartCommand { get; }
    public DelegateCommand StopCommand { get; }
    public DelegateCommand RecordSampleCommand { get; }
    public DisplayPreferences Preferences { get; }
    public DelegateCommand OpenToolboxCommand { get; }
    public DelegateCommand OpenFishingCommand { get; }
    public DelegateCommand OpenAudioCommand { get; }
    public DelegateCommand OpenAuctionsCommand { get; }
    public DelegateCommand OpenDataFolderCommand { get; }
    public DelegateCommand OpenSettingsCommand { get; }
    public DelegateCommand CloseSettingsCommand { get; }
    public DelegateCommand<string> SetLanguageCommand { get; }
    public DelegateCommand<string> SetThemeCommand { get; }
    public DelegateCommand LoginCommand { get; }
    public DelegateCommand LogoutCommand { get; }
    public string? LoggedInUserName
    {
        get => _loggedInUserName;
        private set
        {
            if (!SetProperty(ref _loggedInUserName, value)) return;
            RaisePropertyChanged(nameof(IsLoggedIn));
            RaisePropertyChanged(nameof(IsLoggedOut));
        }
    }
    public bool IsLoggedIn => !string.IsNullOrEmpty(LoggedInUserName);
    public bool IsLoggedOut => !IsLoggedIn;

    private void OnLoginChanged(string? user)
    {
        LoggedInUserName = user;
        LoginCommand.RaiseCanExecuteChanged();
        LogoutCommand.RaiseCanExecuteChanged();
    }
    private async Task RestoreLoginAsync()
    {
        try { await _authentication.RestoreAsync(Session.Settings.ServerApiBaseUrl); }
        catch (Exception ex) { Notifications.Enqueue("恢复登录失败，可点击登录重试：" + ex.Message); }
    }
    private async Task LoginAsync()
    {
        try { if (await _authentication.RestoreAsync(Session.Settings.ServerApiBaseUrl) is not null) return; }
        catch (Exception ex) { Notifications.Enqueue("连接失败，请重试：" + ex.Message); return; }
        var dialog = new LoginWindow(_authentication, Session.Settings.ServerApiBaseUrl)
        { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() == true)
        {
            LoggedInUserName = dialog.UserName;
        }
        LoginCommand.RaiseCanExecuteChanged();
        LogoutCommand.RaiseCanExecuteChanged();

    }

    private async Task LogoutAsync()
    {
        try
        {
            await _authentication.LogoutAsync(Session.Settings.ServerApiBaseUrl);
            LoggedInUserName = null;
            Notifications.Enqueue("已登出");
        }
        catch (Exception ex) { Notifications.Enqueue(ex.Message); }
        LoginCommand.RaiseCanExecuteChanged();
        LogoutCommand.RaiseCanExecuteChanged();
    }
    private bool _isFishingModuleActive;
    public bool IsFishingModuleActive
    {
        get => _isFishingModuleActive;
        private set => SetProperty(ref _isFishingModuleActive, value);
    }
    public bool IsHome => SelectedPageIndex == 2;
    public bool IsFishing => SelectedPageIndex is 0 or 1;
    public bool IsAuctions => SelectedPageIndex == 3;
    public bool IsSettingsPage => SelectedPageIndex == 4;
    public bool IsRunPage => SelectedPageIndex == 0;
    public bool IsAudioPage => SelectedPageIndex == 1;
    public bool IsSettingsClosed => !IsSettingsOpen;
    public bool IsSettingsOpen => IsSettingsPage;

    public int SelectedPageIndex
    {
        get => _selectedPageIndex;
        set
        {
            if (value is < 0 or > 6) return;
            var previous = _selectedPageIndex;
            if (SetProperty(ref _selectedPageIndex, value))
            {
                UpdateSelectedTools();
                RaisePageProperties();
                if (_initialized) Navigate(value, previous);
            }
        }
    }

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        _ = RestoreLoginAsync();
        Navigate(SelectedPageIndex, 0);
    }

    private void Navigate(int index, int previous)
    {
        if (index == 4)
        {
            IsFishingModuleActive = false;
            return;
        }
        var page = index switch { 0 => PageNames.Run, 1 => PageNames.Audio, 3 => PageNames.Auctions, 5 => "Products", 6 => "Assistant", _ => PageNames.Toolbox };
        _regions.RequestNavigate(RegionNames.MainContent, page, result =>
        {
            if (result.Success)
            {
                IsFishingModuleActive = index is 0 or 1;
                _logger.LogDebug("已导航到页面 {Page}", page);
                return;
            }
            SetProperty(ref _selectedPageIndex, previous, nameof(SelectedPageIndex));
            RaisePageProperties();
            var message = "页面打开失败：" + (result.Exception?.Message ?? "导航未完成");
            _logger.LogError(result.Exception, "页面打开失败：{Page}", page);
            Notifications.Enqueue(message);
        });
    }

    private void RaisePageProperties()
    {
        RaisePropertyChanged(nameof(IsHome));
        RaisePropertyChanged(nameof(IsAuctions));
        RaisePropertyChanged(nameof(IsFishing));
        RaisePropertyChanged(nameof(IsRunPage));
        RaisePropertyChanged(nameof(IsAudioPage));
        RaisePropertyChanged(nameof(IsSettingsPage));
        RaisePropertyChanged(nameof(IsSettingsOpen));
        RaisePropertyChanged(nameof(IsSettingsClosed));
    }

    private void UpdateSelectedTools()
    {
        foreach (var tool in Tools) tool.IsSelected = SelectedPageIndex == tool.NavigationIndex;
    }

    public void Dispose()
    {
        _notificationSubscription.Dispose();
        _navigationSubscription.Dispose();
        Notifications.Dispose();
        _authentication.LoginChanged -= OnLoginChanged;
        _authentication.Dispose();
    }
}
