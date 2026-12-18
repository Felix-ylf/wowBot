using Microsoft.Extensions.Logging;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Services.Audio;

namespace cn.felix.wowBot.Client.Services;

/// <summary>
/// 钓鱼主循环：按键抛竿 → 立即监听咬钩声 → 按互动键收杆 → 再来一次。
/// 咬钩由 <see cref="AudioBiteDetector"/> 判定，全程只发送键盘输入。
/// </summary>
public sealed class FishingBot : IFishingBot
{
    private readonly BotSettings _settings;
    private readonly IAudioBiteDetector _audio;
    private readonly ILogger<FishingBot> _logger;

    private CancellationTokenSource? _cts;
    private Thread? _thread;
    private volatile BotState _state = BotState.Idle;

    public FishingBot(
        BotSettings settings,
        IAudioBiteDetector audio, ILogger<FishingBot> logger)
    {
        _settings = settings;
        _audio = audio;
        _logger = logger;
    }

    public event Action<BotState>? StateChanged;

    public event Action<int>? FishCaught;

    public BotState State => _state;

    public bool IsRunning => _thread is { IsAlive: true };

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _thread = new Thread(() => Run(token))
        {
            IsBackground = true,
            Name = "wowBot-FishingLoop"
        };

        _thread.Start();
    }

    public void Stop()
    {
        _cts?.Cancel();
        _thread?.Join(4000);
        _thread = null;
        _cts?.Dispose();
        _cts = null;
        SetState(BotState.Idle);
    }

    private void Run(CancellationToken token)
    {
        var settings = _settings;

        if (!_audio.HasFingerprint)
        {
            _logger.LogWarning("还没有咬钩声音样本：先到「音频校准」页按 F10 录一次真实咬钩声");
            SetState(BotState.Error);
            return;
        }

        if (!_audio.EnsureStarted(out var audioError))
        {
            _logger.LogError("音频采集失败：{Reason}", audioError ?? "未知错误");
            SetState(BotState.Error);
            return;
        }

        var random = new Random();
        var caught = 0;

        _logger.LogInformation("自动钓鱼启动：按键抛竿，立即监听咬钩声，按互动键收杆");
        _logger.LogDebug("音频配置：阈值 {Threshold:F2}，样本 {SamplePath}，采集 {IsAudioRunning}",
            _audio.MatchThreshold, _audio.SamplePath, _audio.IsRunning);
        _logger.LogInformation("收杆互动键：{InteractKey}（与游戏内的互动键绑定保持一致）", settings.InteractKey);

        try
        {
            while (!token.IsCancellationRequested)
            {
                if (!WowWindowService.TryFind(out var window))
                {
                    _logger.LogWarning("没找到《魔兽世界》窗口，已停止");
                    SetState(BotState.Error);
                    return;
                }

                if (!WowWindowService.Focus(window.Handle))
                {
                    _logger.LogWarning("无法把游戏切到前台，请手动点一下游戏窗口");
                    Sleep(800, token);
                    continue;
                }

                SetState(BotState.Casting);

                InputService.PressKey(InputService.ToVirtualKey(settings.CastKey));
                _audio.Arm();
                _logger.LogInformation("抛竿（按 {CastKey}）", settings.CastKey);

                if (token.IsCancellationRequested)
                {
                    break;
                }

                SetState(BotState.WaitingBite);
                _logger.LogInformation("开始听咬钩声（最多 {TimeoutSeconds} 秒）", settings.BiteTimeoutSeconds);
                var bite = _audio.WaitBite(settings.BiteTimeoutSeconds * 1000, token);

                if (!bite)
                {
                    if (token.IsCancellationRequested)
                    {
                        _logger.LogInformation("已手动停止");
                        break;
                    }

                    _logger.LogInformation("等待咬钩超时，重新抛竿；最高相似度 {PeakSimilarity:F2}（第 {PeakAtSeconds:F1} 秒），阈值 {Threshold:F2}",
                        _audio.PeakSimilarity, _audio.PeakAtMs / 1000.0, _audio.MatchThreshold);
                    Sleep(300, token);
                    continue;
                }

                SetState(BotState.Bite);
                if (!WowWindowService.IsForeground(window.Handle) && !WowWindowService.Focus(window.Handle))
                {
                    _logger.LogWarning("无法把游戏切到前台，本次跳过收杆");
                    continue;
                }

                if (token.IsCancellationRequested)
                {
                    break;
                }

                SetState(BotState.Looting);
                InputService.PressKey(InputService.ToVirtualKey(settings.InteractKey));
                _logger.LogInformation("听到咬钩声，按 {InteractKey} 收杆（相似度 {Similarity:F2}，阈值 {Threshold:F2}）",
                    settings.InteractKey, _audio.Similarity, _audio.MatchThreshold);
                Sleep(random.Next(500, 800), token);

                caught++;
                FishCaught?.Invoke(caught);

                if (settings.MaxFish > 0 && caught >= settings.MaxFish)
                {
                    _logger.LogInformation("已达到设定数量 {MaxFish}，停止", settings.MaxFish);
                    break;
                }

                Sleep(random.Next(500, 900), token);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "自动钓鱼运行异常");
            SetState(BotState.Error);
        }
        finally
        {
            SetState(BotState.Idle);
            _logger.LogInformation("自动钓鱼已停止");
        }
    }

    private static void Sleep(int milliseconds, CancellationToken token)
    {
        if (milliseconds > 0)
        {
            token.WaitHandle.WaitOne(milliseconds);
        }
    }

    private void SetState(BotState state)
    {
        _state = state;
        StateChanged?.Invoke(state);
    }
}
