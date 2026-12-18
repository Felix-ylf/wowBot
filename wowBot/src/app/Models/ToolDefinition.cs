using Prism.Commands;
using Prism.Mvvm;

namespace cn.felix.wowBot.Client.Models;

public sealed class ToolDefinition : BindableBase
{
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Details { get; init; }
    public required string Icon { get; init; }
    public required int NavigationIndex { get; init; }
    public string Status { get; init; } = "可使用";
    public string[] Features { get; init; } = [];
    public DelegateCommand? Command { get; set; }
}

public sealed class ToolCatalog
{
    public IList<ToolDefinition> Tools { get; } = new List<ToolDefinition>();

    public void Register(ToolDefinition tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        if (Tools.Any(x => x.NavigationIndex == tool.NavigationIndex || x.Name == tool.Name))
            throw new InvalidOperationException($"工具已注册或导航编号重复：{tool.Name}");
        Tools.Add(tool);
    }
}
