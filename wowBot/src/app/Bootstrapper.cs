using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using Prism.Ioc;
using WowBot.Logging;
using WowBot.Models;
using WowBot.Presentation;
using WowBot.Services;
using WowBot.Services.Audio;

namespace WowBot;

/// <summary>Application registrations shared by the shell and integration checks.</summary>
public static class Bootstrapper
{
    public static void RegisterServices(IContainerRegistry registry, Dispatcher dispatcher, AppLogging logging)
    {
        registry.RegisterInstance<ILoggerFactory>(logging.Factory);
        registry.Register(typeof(ILogger<>), typeof(Logger<>));
        registry.RegisterInstance(logging.UiBuffer);
        var settingsStore = new SettingsStore(logging.Factory.CreateLogger<SettingsStore>());
        registry.RegisterInstance<ISettingsStore>(settingsStore);
        registry.RegisterInstance<BotSettings>(settingsStore.Load());
        registry.RegisterInstance<Dispatcher>(dispatcher);
        registry.RegisterSingleton<IAudioBiteDetector, AudioBiteDetector>();
        registry.RegisterSingleton<IFishingBot, FishingBot>();
        registry.RegisterSingleton<BotSession>();
        registry.RegisterSingleton<DisplayPreferences>();
        registry.RegisterSingleton<IWindowHotkeyService, WindowHotkeyService>();
    }
}
