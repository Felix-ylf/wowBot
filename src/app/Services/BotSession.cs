using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using Prism.Events;
using Prism.Mvvm;
using cn.felix.wowBot.Client.Events;
using cn.felix.wowBot.Client.Logging;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Presentation;
using cn.felix.wowBot.Client.Services.Audio;

namespace cn.felix.wowBot.Client.Services;

/// <summary>
/// Shared application state and operations. Pages never create their own bot or audio capture.
/// Background callbacks are marshalled to the UI dispatcher before changing bound properties.
/// </summary>
public sealed class BotSession : BindableBase, IDisposable
{
    private readonly IFishingBot _bot;
    private readonly IAudioBiteDetector _audio;
    private readonly ISettingsStore _settingsStore;
    private readonly IEventAggregator _events;
    private readonly Dispatcher _dispatcher;
    private readonly ILogger<BotSession> _logger;
    private readonly UiLogBuffer _logBuffer;
    private int _logUpdatePending;
    private readonly DispatcherTimer _windowTimer;
    private readonly DispatcherTimer _audioTimer;
    private readonly ObservableCollection<string> _logs = new();
    private bool _initialized;
    private volatile bool _disposed;
    private bool _isRunning;
    private bool _isAudioRunning;
    private BotState _state;
    private int _caught;
    private string _windowText = "正在查找游戏窗口…";
    private double _levelPercent;
    private string _levelText = "未采集";
    private double _matchPercent;
    private string _matchText = "匹配度 0.00";
    private bool _isMatch;
    private bool _windowFound;
    private bool _hasSample;
    private string _sampleText = "咬钩样本：未录制";

    public BotSession(BotSettings settings, IFishingBot bot, IAudioBiteDetector audio,
        ISettingsStore settingsStore, IEventAggregator events, Dispatcher dispatcher,
        ILogger<BotSession> logger, UiLogBuffer logBuffer)
    {
        Settings = settings;
        Logs = new ReadOnlyObservableCollection<string>(_logs);
        _bot = bot;
        _audio = audio;
        _settingsStore = settingsStore;
        _events = events;
        _dispatcher = dispatcher;
        _logger = logger;
        _logBuffer = logBuffer;
        _windowTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _audioTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };
        _windowTimer.Tick += OnWindowTick;
        _audioTimer.Tick += OnAudioTick;
        _bot.StateChanged += OnBotStateChanged;
        _bot.FishCaught += OnFishCaught;
        _logBuffer.EntriesAvailable += ScheduleLogUpdate;
        Settings.PropertyChanged += OnSettingsChanged;
        UiText.Current.PropertyChanged += OnLanguageChanged;
    }

    public BotSettings Settings { get; }
    public ReadOnlyObservableCollection<string> Logs { get; }
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetProperty(ref _isRunning, value)) return;
            RaisePropertyChanged(nameof(IsConfigurationEditable));
            RaiseDisplayProperties();
        }
    }
    public bool IsAudioRunning { get => _isAudioRunning; private set => SetProperty(ref _isAudioRunning, value); }
    public BotState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value)) RaiseDisplayProperties();
        }
    }
    public string StateText => UiText.Get(State.ToDisplayText());
    public int Caught => _caught;
    public string CaughtText => UiText.Format("已钓：{0} 条", _caught);
    public bool IsConfigurationEditable => !IsRunning;
    public bool WindowFound { get => _windowFound; private set { if (SetProperty(ref _windowFound, value)) RaiseReadiness(); } }
    public bool HasSample { get => _hasSample; private set { if (SetProperty(ref _hasSample, value)) RaiseReadiness(); } }
    public bool AreKeysValid => InputService.TryGetVirtualKey(Settings.CastKey, out var cast)
        && InputService.TryGetVirtualKey(Settings.InteractKey, out var interact)
        && cast != interact && !IsGlobalHotkey(cast) && !IsGlobalHotkey(interact);
    private bool IsGlobalHotkey(ushort key) => new[] { Settings.StartHotkey, Settings.StopHotkey, Settings.RecordHotkey }
        .Any(text => InputService.TryGetVirtualKey(text, out var hotkey) && hotkey == key);
    public bool IsReady => WindowFound && HasSample && AreKeysValid;
    public string ReadyText => UiText.Format("{0} / 3 已就绪", (WindowFound ? 1 : 0) + (HasSample ? 1 : 0) + (AreKeysValid ? 1 : 0));
    public string KeySummary => AreKeysValid ? UiText.Format("抛竿 {0} / 互动 {1}", Settings.CastKey, Settings.InteractKey) : UiText.Get("按键无效或与钓鱼快捷键冲突");
    public string SampleActionText => UiText.Get(HasSample ? "已录制 · 重新校准 →" : "未录制 · 前往校准 →");
    public string GlobalStatusText => UiText.Get(IsRunning ? "无人值守钓鱼运行中" : "当前无运行任务");
    public string ToolStatusText => UiText.Get(IsRunning ? "工具运行中" : "声音识别模式");
    public string AudioFooterText => UiText.Get(HasSample ? "样本已准备好，可以返回运行控制。" : "完成样本录制后，再开始自动钓鱼。");
    public string ActionHint => UiText.Get(IsRunning ? "参数已锁定 · 停止后可修改" : "设置完成后，即可开始");
    public string MonitorTitle => State == BotState.Idle
        ? UiText.Get(IsReady ? "一切就绪，等待开始" : "请检查启动准备") : StateText;
    public string MonitorHint => UiText.Get(State switch
    {
        BotState.Idle => IsReady ? "点击开始钓鱼，或回到游戏按 F8。" : "请先启动游戏、录制声音样本并确认按键。",
        BotState.Casting => "正在发送抛竿按键。",
        BotState.WaitingBite => "等待咬钩声，匹配后自动发送互动键。",
        BotState.Bite => "监测到咬钩，准备发送互动键。",
        BotState.Looting => "正在收杆拾取，随后开始下一竿。",
        _ => "运行发生异常，请查看下方日志。"
    });
    public string LevelValue => IsAudioRunning ? _audio.LevelDb.ToString("F1") : "—";
    public string MatchValue => IsAudioRunning ? _audio.Similarity.ToString("F2") : "—";
    public string ThresholdText => UiText.Format("当前判定阈值 {0:F2}", Settings.AudioMatchThreshold);
    public string ListeningText => UiText.Get(IsAudioRunning ? "● 正在监听" : "等待监听");
    public string SampleStatusText => UiText.Get(HasSample ? "已就绪" : "待录制");
    public string SampleName => HasSample ? Path.GetFileName(_audio.SamplePath) : UiText.Get("还没有咬钩样本");
    public string SampleDetails => UiText.Get(HasSample ? "最近 2 秒音频 · 已生成声音指纹" : "开始监听后，按 F10 保存样本");
    public string SampleHint => UiText.Get(HasSample ? "需要更换声音样本？重新录制将替换当前样本。" : "请先录制一次咬钩样本，再进入运行控制开始钓鱼。");
    public string WindowText { get => _windowText; private set => SetProperty(ref _windowText, value); }
    public double LevelPercent { get => _levelPercent; private set => SetProperty(ref _levelPercent, value); }
    public string LevelText { get => _levelText; private set => SetProperty(ref _levelText, value); }
    public double MatchPercent { get => _matchPercent; private set => SetProperty(ref _matchPercent, value); }
    public string MatchText { get => _matchText; private set => SetProperty(ref _matchText, value); }
    public bool IsMatch { get => _isMatch; private set => SetProperty(ref _isMatch, value); }
    public string SampleText { get => _sampleText; private set => SetProperty(ref _sampleText, value); }

    public void Initialize()
    {
        if (_initialized || _disposed) return;
        _initialized = true;
        _audio.MatchThreshold = Settings.AudioMatchThreshold;
        _audio.LoadSample();
        RefreshLogs();
        RefreshSample();
        RefreshWindow();
        RefreshAudio();
        _windowTimer.Start();
        _audioTimer.Start();
    }

    public void StartBot()
    {
        if (_disposed || _bot.IsRunning) return;
        if (!AreKeysValid)
        {
            Notify("请检查按键配置，避开 F8、F9、F10，并使用不同的抛竿键与互动键");
            return;
        }
        if (!WowWindowService.TryFind(out var window))
        {
            _logger.LogWarning("没找到 WoW 无限版本客户端窗口，请先启动游戏并进入游戏画面");
            Notify("未找到游戏窗口，请先启动游戏");
            return;
        }
        if (!_audio.HasFingerprint)
        {
            _logger.LogWarning("还没有咬钩声音样本：先到「音频校准」页录一次真实咬钩声");
            Notify("请先到「音频校准」页录制咬钩声音样本");
            return;
        }
        _audio.MatchThreshold = Settings.AudioMatchThreshold;
        if (_audio.MatchThreshold > 0.85)
            _logger.LogWarning("声音阈值 {Threshold:F2} 太高，建议 0.70~0.80", _audio.MatchThreshold);
        OnFishCaught(0);
        _bot.Start();
        IsRunning = _bot.IsRunning;
        _logger.LogInformation("开始自动钓鱼（窗口：{WindowTitle}）", window.Title);
    }

    public void StopBot()
    {
        if (_disposed || !_bot.IsRunning) return;
        _logger.LogInformation("正在停止…");
        _bot.Stop();
        IsRunning = false;
    }

    public void StartAudio()
    {
        if (_disposed) return;
        if (_audio.EnsureStarted(out var error))
        {
            _logger.LogInformation("已请求音频监听，样本就绪：{HasSample}", _audio.HasFingerprint);
            Notify("音频监听已启动，在咬钩水花响起时按 F10 录制样本");
        }
        else
        {
            var message = UiText.Get("音频采集启动失败：") + (error ?? UiText.Get("未知错误"));
            _logger.LogError("音频采集启动失败：{Reason}", error ?? "未知错误");
            Notify(message);
        }
        RefreshAudio();
    }

    public void StopAudio()
    {
        if (_disposed) return;
        if (IsRunning) { Notify("运行期间无法停止音频监听"); return; }
        _audio.Stop();
        _logger.LogInformation("音频监听已停止");
        Notify("音频监听已停止");
        RefreshAudio();
    }

    public void RecordSample()
    {
        if (_disposed) return;
        if (IsRunning) { Notify("运行期间无法修改声音样本"); return; }
        if (!_audio.EnsureStarted(out var error))
        {
            var failure = UiText.Get("音频采集启动失败：") + (error ?? UiText.Get("未知错误"));
            _logger.LogError("音频采集启动失败：{Reason}", error ?? "未知错误");
            Notify(failure);
            RefreshAudio();
            return;
        }
        if (_audio.SaveRecentAsSample(2.0, out var message))
        {
            _logger.LogInformation("咬钩样本已保存：{SamplePath}，{Details}", _audio.SamplePath, message);
            Settings.AudioMatchThreshold = _audio.MatchThreshold;
            Notify("咬钩样本已保存");
        }
        else
        {
            _logger.LogWarning("录制样本失败：{Reason}", message);
            Notify(UiText.Get("录制样本失败：") + message);
        }
        RefreshSample();
        RefreshAudio();
    }

    public void InitializeSample()
    {
        if (_disposed) return;
        if (IsRunning) { Notify("运行期间无法修改声音样本"); return; }
        if (_audio.InitializeSample(out var message))
        {
            _logger.LogInformation("{Message}", message);
            Notify("初始化样本已就绪");
        }
        else
        {
            _logger.LogError("{Message}", message);
            Notify(message);
        }
        RefreshSample();
        RefreshAudio();
    }

    public void OpenDataFolder()
    {
        if (_disposed) return;
        try
        {
            Process.Start(new ProcessStartInfo(AppPaths.Root) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "打开数据目录失败：{Directory}", AppPaths.Root);
            Notify(UiText.Get("打开目录失败：") + ex.Message);
        }
    }

    public void SaveHotkeys(string start, string stop, string record)
    {
        Settings.StartHotkey = start;
        Settings.StopHotkey = stop;
        Settings.RecordHotkey = record;
        _settingsStore.Save(Settings);
        UiText.Current.SetHotkeys(start, stop, record);
    }

    public void InitializeParameters()
    {
        if (_disposed || _bot.IsRunning) return;
        Settings.ApplyFishingParameters(_settingsStore.LoadFishingDefaults());
        _settingsStore.Save(Settings);
        _logger.LogInformation("钓鱼参数已初始化并保存：{SettingsPath}", AppPaths.FishingSettingsFile);
        Notify("钓鱼参数已初始化");
    }

    private void ScheduleLogUpdate()
    {
        if (_disposed || _dispatcher.HasShutdownStarted || Interlocked.Exchange(ref _logUpdatePending, 1) != 0) return;
        _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            Interlocked.Exchange(ref _logUpdatePending, 0);
            if (!_disposed) RefreshLogs();
        }));
    }

    private void RefreshLogs()
    {
        foreach (var entry in _logBuffer.Drain())
        {
            _logs.Add(entry);
            while (_logs.Count > UiLogBuffer.Capacity) _logs.RemoveAt(0);
        }
    }

    private void Notify(string message) => OnUi(() => _events.GetEvent<NotificationEvent>().Publish(UiText.Get(message)));

    private void OnBotStateChanged(BotState state) => OnUi(() =>
    {
        State = state;
        IsRunning = _bot.IsRunning;
    });

    private void OnFishCaught(int count) => OnUi(() =>
    {
        _caught = count;
        RaisePropertyChanged(nameof(CaughtText));
        RaisePropertyChanged(nameof(Caught));
    });

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        RaiseReadiness();
        if (e.PropertyName == nameof(BotSettings.AudioMatchThreshold))
            OnUi(() =>
            {
                _audio.MatchThreshold = Settings.AudioMatchThreshold;
                RefreshSample();
                RefreshAudio();
            });
    }

    private void OnWindowTick(object? sender, EventArgs e) => RefreshWindow();
    private void OnAudioTick(object? sender, EventArgs e) => RefreshAudio();

    private void RefreshWindow()
    {
        if (_bot.IsRunning) return;
        WindowFound = WowWindowService.TryFind(out var window);
        WindowText = WindowFound
            ? UiText.Format("已连接：{0}（{1}×{2}）", window.Title, window.ClientWidth, window.ClientHeight)
            : UiText.Get("未找到游戏窗口");
    }

    private void RefreshAudio()
    {
        // A worker may finish just after its last state event. Polling also restores command availability.
        IsRunning = _bot.IsRunning;
        IsAudioRunning = _audio.IsRunning;
        var db = _audio.LevelDb;
        LevelPercent = Math.Clamp((db + 70) / 70 * 100, 0, 100);
        LevelText = IsAudioRunning ? $"{db:F0} dBFS" : UiText.Get("未采集");
        var similarity = _audio.Similarity;
        MatchPercent = Math.Clamp(similarity * 100, 0, 100);
        MatchText = UiText.Format("匹配度 {0:F2} / 阈值 {1:F2}", similarity, _audio.MatchThreshold);
        IsMatch = similarity >= _audio.MatchThreshold;
        RaisePropertyChanged(nameof(LevelValue));
        RaisePropertyChanged(nameof(MatchValue));
        RaisePropertyChanged(nameof(ThresholdText));
        RaisePropertyChanged(nameof(ListeningText));
    }

    private void RefreshSample()
    {
        HasSample = _audio.HasFingerprint;
        SampleText = HasSample
            ? UiText.Format("咬钩样本：已加载（{0}），匹配阈值 {1:F2}", Path.GetFileName(_audio.SamplePath), _audio.MatchThreshold)
            : UiText.Get("咬钩样本：未录制 —— 听到水花声时按 F10 保存按键前最近 2 秒");
        foreach (var name in new[] { nameof(SampleName), nameof(SampleDetails), nameof(SampleHint), nameof(SampleStatusText), nameof(SampleActionText), nameof(AudioFooterText) }) RaisePropertyChanged(name);
    }

    private void RaiseReadiness()
    {
        foreach (var name in new[] { nameof(AreKeysValid), nameof(IsReady), nameof(ReadyText), nameof(KeySummary), nameof(SampleActionText), nameof(MonitorTitle), nameof(MonitorHint) }) RaisePropertyChanged(name);
    }

    private void RaiseDisplayProperties()
    {
        foreach (var name in new[] { nameof(StateText), nameof(GlobalStatusText), nameof(ToolStatusText), nameof(ActionHint), nameof(MonitorTitle), nameof(MonitorHint), nameof(CaughtText) }) RaisePropertyChanged(name);
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        RaiseDisplayProperties();
        RaiseReadiness();
        RefreshWindow();
        RefreshSample();
        RefreshAudio();
    }

    private void OnUi(Action action)
    {
        if (_disposed || _dispatcher.HasShutdownStarted) return;
        if (_dispatcher.CheckAccess()) action();
        else _dispatcher.BeginInvoke(() => { if (!_disposed) action(); });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _windowTimer.Stop();
        _audioTimer.Stop();
        _windowTimer.Tick -= OnWindowTick;
        _audioTimer.Tick -= OnAudioTick;
        Settings.PropertyChanged -= OnSettingsChanged;
        UiText.Current.PropertyChanged -= OnLanguageChanged;
        _bot.StateChanged -= OnBotStateChanged;
        _bot.FishCaught -= OnFishCaught;
        _logBuffer.EntriesAvailable -= ScheduleLogUpdate;
        _bot.Stop();
        _audio.Dispose();
        _settingsStore.Save(Settings);
    }
}
