using Prism.Ioc;
using Prism.Modularity;
using cn.felix.wowBot.client.Navigation;
using cn.felix.wowBot.client.ViewModels;
using cn.felix.wowBot.client.Views;

namespace cn.felix.wowBot.client.Modules;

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
