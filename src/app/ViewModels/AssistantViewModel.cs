using System.Collections.ObjectModel;
using System.IO;
using NAudio.Wave;
using cn.felix.wowBot.Client.Services.Audio;
using System.Speech.Synthesis;
using System.Windows;
using Prism.Commands;
using Prism.Mvvm;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Services;
using cn.felix.wowBot.Model.Assistant;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class AssistantChartViewModel(AssistantChart chart)
{
    public string Title => chart.Title;
    public ISeries[] Series { get; } = [new ColumnSeries<double> { Values = chart.Values.ToArray(), Name = chart.Unit }];
    public Axis[] XAxes { get; } = [new Axis { Labels = chart.Labels.ToArray(), LabelsRotation = 30 }];
    public Axis[] YAxes { get; } = [new Axis { Name = chart.Unit }];
}

public sealed class AssistantViewModel : BindableBase
{
    private readonly AuthenticationClient api;
    private readonly BotSettings settings;
    private CancellationTokenSource? pending;
    private AssistantRecorder? recorder;
    private CancellationTokenSource? voicePending;
    private SpeechSynthesizer? speaker;
    private WaveOutEvent? playback;
    private WaveFileReader? playbackReader;
    private string input = "", status = "点击检查连接；模型尚未接入时不会生成回答。", lastAnswer = "";
    private bool busy;
    private string? sessionToken;
    public AssistantViewModel(AuthenticationClient api, BotSettings settings)
    {
        this.api = api; this.settings = settings;
        SendCommand = new DelegateCommand(async () => await SendAsync(), () => !Busy && !string.IsNullOrWhiteSpace(Input)).ObservesProperty(() => Busy).ObservesProperty(() => Input);
        CancelCommand = new DelegateCommand(() => pending?.Cancel(), () => Busy).ObservesProperty(() => Busy);
        CheckCommand = new DelegateCommand(async () => { try { Status = (await api.GetAsync<AssistantCapabilities>(settings.ServerApiBaseUrl, "api/assistant/capabilities")).Status; } catch (Exception ex) { Status = ex.Message; } });
        ClearCommand = new DelegateCommand(Clear, () => !Busy).ObservesProperty(() => Busy);
        ListenCommand = new DelegateCommand(Listen, () => !Busy).ObservesProperty(() => Busy);
        SpeakCommand = new DelegateCommand(Speak);
        PlayAudioCommand = new DelegateCommand<AssistantMessage>(PlayAudio);
        StopVoiceCommand = new DelegateCommand(StopVoice);
    }
    public ObservableCollection<AssistantMessage> Messages { get; } = [];
    public ObservableCollection<AssistantChartViewModel> Charts { get; } = [];
    public ObservableCollection<string> Sources { get; } = [];
    public string Input { get => input; set { if (SetProperty(ref input, value)) RaisePropertyChanged(nameof(HasInput)); } }
    public bool HasInput => !string.IsNullOrWhiteSpace(Input);
    public string Status { get => status; private set => SetProperty(ref status, value); }
    public bool Busy { get => busy; private set => SetProperty(ref busy, value); }
    public bool AutoSpeak { get; set; }
    public DelegateCommand SendCommand { get; }
    public DelegateCommand CancelCommand { get; }
    public DelegateCommand CheckCommand { get; }
    public DelegateCommand ClearCommand { get; }
    public DelegateCommand ListenCommand { get; }
    public DelegateCommand SpeakCommand { get; }
    public DelegateCommand<AssistantMessage> PlayAudioCommand { get; }
    public DelegateCommand StopVoiceCommand { get; }
    private void Clear() { StopVoice(); Messages.Clear(); Charts.Clear(); Sources.Clear(); lastAnswer = ""; }
    private async Task SendAsync(AssistantAudio? audio = null)
    {
        if (Busy) return;
        if (audio is null && Input.Length > 4000) { Status = "问题不能超过 4000 字。"; return; }
        if (sessionToken != api.AccessToken) { Clear(); sessionToken = api.AccessToken; }
        StopVoice();
        var question = new AssistantMessage("user", audio is null ? Input.Trim() : "[语音消息]", audio);
        var history = Messages.TakeLast(10).ToList();
        while (history.Count > 0 && (history.Sum(m => m.Text.Length) + question.Text.Length > 24000 || history.Sum(m => (long)(m.Audio?.Data.Length ?? 0)) + (audio?.Data.Length ?? 0) > (32000 * 60 + 44) * 3)) history.RemoveAt(0);
        history.Add(question); Messages.Add(question);
        Busy = true; if (audio is null) Input = ""; Charts.Clear(); Sources.Clear(); lastAnswer = "";
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(190)); pending = cancellation;
        Status = "正在思考…";
        var answerIndex = Messages.Count;
        Messages.Add(new("assistant", ""));
        try
        {
            var response = await api.StreamAssistantAsync(settings.ServerApiBaseUrl, new AssistantRequest(history), text =>
            {
                if (sessionToken != api.AccessToken) { cancellation.Cancel(); return; }
                Messages[answerIndex] = new("assistant", Messages[answerIndex].Text + text);
                Status = "正在生成回答…";
            }, cancellation.Token);
            if (sessionToken != api.AccessToken) { Clear(); Status = "登录状态已改变，请重新提问。"; return; }
            Messages[answerIndex] = new("assistant", response.Text); lastAnswer = response.Text;
            foreach (var chart in response.Charts) Charts.Add(new(chart));
            foreach (var source in response.Sources) Sources.Add(source);
            Status = response.Charts.Count > 0 ? "回答完成；图表来自本次实际查询。" : "回答完成。";
            if (AutoSpeak) Speak();
        }
        catch (OperationCanceledException) { if (Messages.Count > answerIndex) Messages.RemoveAt(answerIndex); Messages.Remove(question); Status = "请求已取消或超时。"; }
        catch (Exception ex) { if (Messages.Count > answerIndex) Messages.RemoveAt(answerIndex); Messages.Remove(question); Status = ex.Message; }
        finally { pending = null; Busy = false; }
    }
    private async void Listen()
    {
        StopVoice();
        var cancellation = new CancellationTokenSource();
        voicePending = cancellation;
        var token = api.AccessToken;
        AssistantRecorder? current = null;
        try
        {
            current = new AssistantRecorder(); recorder = current;
            current.Start();
            Status = "正在录音，松开发送（最长 60 秒）…";
            var data = await current.Completion;
            if (cancellation.IsCancellationRequested || token != api.AccessToken) return;
            recorder = null;
            current.Dispose(); current = null;
            if (data.Length < 3244) { Status = "录音太短，请按住按钮说话。"; return; }
            Status = "正在检查模型音频支持…";
            var capabilities = await api.GetAsync<AssistantCapabilities>(settings.ServerApiBaseUrl, "api/assistant/capabilities", cancellation.Token);
            if (cancellation.IsCancellationRequested || token != api.AccessToken) return;
            if (!capabilities.AudioInputAvailable) { Status = "当前服务未启用音频输入，请配置支持音频的模型或使用文字。"; return; }
            voicePending = null;
            await SendAsync(new AssistantAudio(data));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!cancellation.IsCancellationRequested) Status = "语音发送失败：" + ex.Message; }
        finally
        {
            if (ReferenceEquals(recorder, current)) recorder = null;
            current?.Dispose();
            if (ReferenceEquals(voicePending, cancellation)) voicePending = null;
            cancellation.Dispose();
        }
    }
    public void FinishListening() => recorder?.Finish();
    private void Speak()
    {
        if (string.IsNullOrWhiteSpace(lastAnswer)) { Status = "暂无可播报的回答。"; return; }
        try
        {
            StopVoice(); speaker = new SpeechSynthesizer();
            var voice = speaker.GetInstalledVoices().FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("zh"));
            if (voice is null) { Status = "未安装 Windows 中文语音，请安装后重试。"; return; }
            speaker.SelectVoice(voice.VoiceInfo.Name); speaker.SpeakAsync(lastAnswer);
        }
        catch (Exception ex) { Status = "播报不可用：" + ex.Message; }
    }
    private void PlayAudio(AssistantMessage message)
    {
        if (message?.Audio is null) return;
        StopVoice();
        try
        {
            playbackReader = new WaveFileReader(new MemoryStream(message.Audio.Data, writable: false));
            var output = new WaveOutEvent();
            playback = output;
            output.PlaybackStopped += (_, e) => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!ReferenceEquals(playback, output)) return;
                StopPlayback();
                if (e.Exception is not null) Status = "语音播放失败：" + e.Exception.Message;
            }));
            output.Init(playbackReader);
            output.Play();
        }
        catch (Exception ex)
        {
            StopPlayback();
            Status = "语音播放失败：" + ex.Message;
        }
    }
    private void StopPlayback()
    {
        var output = playback; playback = null;
        output?.Stop(); output?.Dispose();
        playbackReader?.Dispose(); playbackReader = null;
    }
    public void StopVoice()
    {
        StopPlayback();
        voicePending?.Cancel(); voicePending = null;
        var current = recorder; recorder = null; current?.Dispose();
        speaker?.SpeakAsyncCancelAll(); speaker?.Dispose(); speaker = null;
    }
}


