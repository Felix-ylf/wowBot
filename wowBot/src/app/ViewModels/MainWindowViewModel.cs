using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.Logging;
using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Navigation.Regions;
using cn.felix.wowBot.client.Events;
using cn.felix.wowBot.client.Navigation;
using cn.felix.wowBot.client.Services;
using cn.felix.wowBot.client.Presentation;

namespace cn.felix.wowBot.client.ViewModels;

public sealed class MainWindowViewModel : BindableBase, IDisposable
{
    private readonly IRegionManager _regions;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly SubscriptionToken _notificationSubscription;
    private readonly SubscriptionToken _navigationSubscription;
    private bool _initialized;
    private int _selectedPageIndex = 2;
    private bool _isSettingsOpen;

    public MainWindowViewModel(BotSession session, IRegionManager regions, IEventAggregator events,
        ILogger<MainWindowViewModel> logger, DisplayPreferences preferences)
    {
        Session = session;
        _regions = regions;
        _logger = logger;
        Preferences = preferences;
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
        OpenDataFolderCommand = new DelegateCommand(session.OpenDataFolder);
        OpenSettingsCommand = new DelegateCommand(() => IsSettingsOpen = true);
        CloseSettingsCommand = new DelegateCommand(() => IsSettingsOpen = false, () => IsSettingsOpen).ObservesProperty(() => IsSettingsOpen);
        SetLanguageCommand = new DelegateCommand<string>(preferences.SetLanguage);
        SetThemeCommand = new DelegateCommand<string>(preferences.SetTheme);
    }

    public BotSession Session { get; }
    public SnackbarMessageQueue Notifications { get; } = new(TimeSpan.FromSeconds(3));
    public DelegateCommand StartCommand { get; }
    public DelegateCommand StopCommand { get; }
    public DelegateCommand RecordSampleCommand { get; }
    public DisplayPreferences Preferences { get; }
    public DelegateCommand OpenToolboxCommand { get; }
    public DelegateCommand OpenFishingCommand { get; }
    public DelegateCommand OpenAudioCommand { get; }
    public DelegateCommand OpenDataFolderCommand { get; }
    public DelegateCommand OpenSettingsCommand { get; }
    public DelegateCommand CloseSettingsCommand { get; }
    public DelegateCommand<string> SetLanguageCommand { get; }
    public DelegateCommand<string> SetThemeCommand { get; }
    public bool IsHome => SelectedPageIndex == 2;
    public bool IsFishing => !IsHome;
    public bool IsRunPage => SelectedPageIndex == 0;
    public bool IsAudioPage => SelectedPageIndex == 1;
    public bool IsWorkspaceEnabled => !IsSettingsOpen;
    public bool IsSettingsOpen
    {
        get => _isSettingsOpen;
        set { if (SetProperty(ref _isSettingsOpen, value)) RaisePropertyChanged(nameof(IsWorkspaceEnabled)); }
    }

    public int SelectedPageIndex
    {
        get => _selectedPageIndex;
        set
        {
            if (value is < 0 or > 2) return;
            var previous = _selectedPageIndex;
            if (SetProperty(ref _selectedPageIndex, value))
            {
                RaisePageProperties();
                if (_initialized) Navigate(value, previous);
            }
        }
    }

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        Navigate(SelectedPageIndex, 0);
    }

    private void Navigate(int index, int previous)
    {
        var page = index switch { 0 => PageNames.Run, 1 => PageNames.Audio, _ => PageNames.Toolbox };
        _regions.RequestNavigate(RegionNames.MainContent, page, result =>
        {
            if (result.Success)
            {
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
        RaisePropertyChanged(nameof(IsFishing));
        RaisePropertyChanged(nameof(IsRunPage));
        RaisePropertyChanged(nameof(IsAudioPage));
    }

    public void Dispose()
    {
        _notificationSubscription.Dispose();
        _navigationSubscription.Dispose();
        Notifications.Dispose();
    }
}
