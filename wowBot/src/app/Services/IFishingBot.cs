using WowBot.Models;

namespace WowBot.Services;

public interface IFishingBot
{
    event Action<BotState>? StateChanged;
    event Action<int>? FishCaught;
    bool IsRunning { get; }
    void Start();
    void Stop();
}
