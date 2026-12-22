using cn.felix.wowBot.Client.Presentation;
using Prism.Commands;
using Prism.Mvvm;
using Prism.Events;
using cn.felix.wowBot.Client.Events;
using cn.felix.wowBot.Client.Services;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class RunViewModel : BindableBase
{
    private readonly IWindowHotkeyService _hotkeys;
    private string _hotkeyMessage = "";
    public string StartHotkey
    {
        get => Session.Settings.StartHotkey;
        set { if (value != StartHotkey) ApplyHotkeys(value, StopHotkey, RecordHotkey); }
    }
    public string StopHotkey
    {
        get => Session.Settings.StopHotkey;
        set { if (value != StopHotkey) ApplyHotkeys(StartHotkey, value, RecordHotkey); }
    }
    public string RecordHotkey
    {
        get => Session.Settings.RecordHotkey;
        set { if (value != RecordHotkey) ApplyHotkeys(StartHotkey, StopHotkey, value); }
    }
    public string HotkeyMessage { get => _hotkeyMessage; set => SetProperty(ref _hotkeyMessage, value); }

    private void ApplyHotkeys(string start, string stop, string record)
    {
        if (Session.IsRunning) return;
        var texts = new[] { start, stop, record };
        var keys = new List<System.Windows.Input.Key>();
        var codes = new List<ushort>();
        foreach (var text in texts)
        {
            if (!InputService.TryGetVirtualKey(text, out var code) || code == 0x7B)
            {
                HotkeyMessage = UiText.Get("请输入单个字母、数字、F1–F24（除 F12）、Space 或 NumPad0–9。");
                return;
            }
            codes.Add(code);
            keys.Add(System.Windows.Input.KeyInterop.KeyFromVirtualKey(code));
        }
        InputService.TryGetVirtualKey(Session.Settings.CastKey, out var cast);
        InputService.TryGetVirtualKey(Session.Settings.InteractKey, out var interact);
        if (codes.Distinct().Count() != 3 || codes.Contains(cast) || codes.Contains(interact))
        {
            HotkeyMessage = UiText.Get("快捷键不能重复，也不能与抛竿键或互动键相同。");
            return;
        }
        if (!_hotkeys.ReplaceKeys(keys))
        {
            HotkeyMessage = UiText.Get("快捷键被其他程序占用，未应用更改，请选择其他按键。");
            return;
        }
        string Normalize(ushort code) => code is >= 0x30 and <= 0x39 ? ((char)code).ToString()
            : System.Windows.Input.KeyInterop.KeyFromVirtualKey(code).ToString();
        Session.SaveHotkeys(Normalize(codes[0]), Normalize(codes[1]), Normalize(codes[2]));
        RaisePropertyChanged(nameof(StartHotkey));
        RaisePropertyChanged(nameof(StopHotkey));
        RaisePropertyChanged(nameof(RecordHotkey));
        HotkeyMessage = UiText.Get("快捷键已保存并生效。");
    }

    public RunViewModel(BotSession session, IEventAggregator events, IWindowHotkeyService hotkeys)
    {
        Session = session;
        _hotkeys = hotkeys;
        StartCommand = new DelegateCommand(session.StartBot, () => !Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        StopCommand = new DelegateCommand(session.StopBot, () => Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        InitializeParametersCommand = new DelegateCommand(session.InitializeParameters, () => !Session.IsRunning).ObservesProperty(() => Session.IsRunning);
        InitializeSampleCommand = new DelegateCommand(session.InitializeSample, () => !Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        CalibrateCommand = new DelegateCommand(() => events.GetEvent<NavigateEvent>().Publish(1));
    }

    public BotSession Session { get; }
    public DelegateCommand StartCommand { get; }
    public DelegateCommand StopCommand { get; }
    public DelegateCommand InitializeParametersCommand { get; }
    public DelegateCommand InitializeSampleCommand { get; }
    public DelegateCommand CalibrateCommand { get; }
}
