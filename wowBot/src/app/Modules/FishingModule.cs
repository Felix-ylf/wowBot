using Prism.Ioc;
using Prism.Modularity;
using WowBot.Navigation;
using WowBot.ViewModels;
using WowBot.Views;

namespace WowBot.Modules;

/// <summary>Registers the fishing workspace. Future features can add their own modules.</summary>
public sealed class FishingModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterForNavigation<ToolboxView, ToolboxViewModel>(PageNames.Toolbox);
        containerRegistry.RegisterForNavigation<RunView, RunViewModel>(PageNames.Run);
        containerRegistry.RegisterForNavigation<AudioView, AudioViewModel>(PageNames.Audio);
    }

    public void OnInitialized(IContainerProvider containerProvider)
    {
    }
}
