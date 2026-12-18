using Prism.Commands;
using Prism.Events;
using cn.felix.wowBot.Client.Events;
using cn.felix.wowBot.Client.Models;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class ToolboxViewModel
{
    public ToolboxViewModel(IEventAggregator events, ToolCatalog catalog)
    {
        Tools = catalog.Tools.Select(tool =>
        {
            tool.Command = new DelegateCommand(() => events.GetEvent<NavigateEvent>().Publish(tool.NavigationIndex));
            return tool;
        }).ToArray();
        OpenFishingCommand = new DelegateCommand(() => events.GetEvent<NavigateEvent>().Publish(0));
        CalibrateCommand = new DelegateCommand(() => events.GetEvent<NavigateEvent>().Publish(1));
    }

    public IReadOnlyList<ToolDefinition> Tools { get; }
    public int ToolCount => Tools.Count;
    public DelegateCommand OpenFishingCommand { get; }
    public DelegateCommand CalibrateCommand { get; }
}
