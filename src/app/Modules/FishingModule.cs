using Prism.Ioc;
using Prism.Modularity;
using cn.felix.wowBot.Client.Navigation;
using cn.felix.wowBot.Client.ViewModels;
using cn.felix.wowBot.Client.Views;

namespace cn.felix.wowBot.Client.Modules;

/// <summary>Registers the fishing workspace. Future features can add their own modules.</summary>
public sealed class FishingModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterForNavigation<AssistantView, AssistantViewModel>("Assistant");
        containerRegistry.RegisterForNavigation<ProductCatalogView, ProductCatalogViewModel>("Products");
        containerRegistry.RegisterForNavigation<ToolboxView, ToolboxViewModel>(PageNames.Toolbox);
        containerRegistry.RegisterForNavigation<RunView, RunViewModel>(PageNames.Run);
        containerRegistry.RegisterForNavigation<AudioView, AudioViewModel>(PageNames.Audio);
        containerRegistry.RegisterForNavigation<AuctionHouseView, AuctionHouseViewModel>(PageNames.Auctions);
    }

    public void OnInitialized(IContainerProvider containerProvider)
    {
    }
}
