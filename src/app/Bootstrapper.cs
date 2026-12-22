using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using Prism.Ioc;
using cn.felix.wowBot.Client.Logging;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Presentation;
using cn.felix.wowBot.Client.Services;
using cn.felix.wowBot.Client.Services.Audio;

namespace cn.felix.wowBot.Client;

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
        registry.RegisterSingleton<AuthenticationClient>();
        var toolCatalog = new ToolCatalog();
        toolCatalog.Register(new ToolDefinition
        {
            Name = "无人值守钓鱼", Category = "AUTOMATION / FISHING", Description = "听声识别咬钩，自动收杆，循环下一竿。",
            Details = "配置游戏按键与声音样本后，即可开始自动钓鱼。", Icon = "Fish", NavigationIndex = 0,
            Features = ["声音识别", "全局热键", "自动循环"]
        });
        toolCatalog.Register(new ToolDefinition
        {
            Name = "离线拍卖行", Category = "MARKET / AUCTION HOUSE", Description = "按采集批次浏览拍卖行数据，快速筛选物品与价格。",
            Details = "支持物品、品质、价格、等级、数量和时限筛选。", Icon = "Gavel", NavigationIndex = 3,
            Features = ["采集批次", "组合筛选", "分页查询"]
        });
         toolCatalog.Register(new ToolDefinition
        {
            Name = "商品档案", Category = "MARKET / PRODUCTS", Description = "从已上传拍卖行数据查看商品与商业分析报告。",
            Details = "按商品变体和拍卖行查看历史价格与供给变化。", Icon = "ChartLine", NavigationIndex = 5,
            Features = ["商品查询", "价格走势", "供给分析"]
        });
        toolCatalog.Register(new ToolDefinition { Name = "AI 助手", Category = "MARKET / ASSISTANT", Description = "对话查询行情，生成数据图表。", Details = "支持语音输入与回答播报。", Icon = "RobotOutline", NavigationIndex = 6, Features = ["行情问答", "图表报告", "语音交互"] });
        registry.RegisterInstance(toolCatalog);
    }
}
