using cn.felix.wowBot.Client.Models;

namespace cn.felix.wowBot.Client.Services;

public interface IFishingBot
{
    event Action<BotState>? StateChanged;
    event Action<int>? FishCaught;
    bool IsRunning { get; }
    void Start();
    void Stop();
}
