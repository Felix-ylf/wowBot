using cn.felix.wowBot.client.Models;

namespace cn.felix.wowBot.client.Services;

public interface IFishingBot
{
    event Action<BotState>? StateChanged;
    event Action<int>? FishCaught;
    bool IsRunning { get; }
    void Start();
    void Stop();
}
