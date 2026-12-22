namespace cn.felix.wowBot.Service.Assistant;

/// <summary>
/// 第三方通用联网搜索配置。模型无关：仅由后端调用搜索服务，模型只决定是否调用。
/// </summary>
public sealed class AssistantSearchOptions
{
    /// <summary>是否启用联网搜索工具。</summary>
    public bool Enabled { get; init; }

    /// <summary>搜索服务商标识，预留扩展（当前实现为 bocha）。</summary>
    public string Provider { get; init; } = "bocha";

    /// <summary>搜索服务请求地址。</summary>
    public string Endpoint { get; init; } = "https://api.bocha.cn/v1/web-search";

    /// <summary>搜索服务 API Key，不要硬编码进代码库。</summary>
    public string ApiKey { get; init; } = "";

    /// <summary>单次搜索返回的最大网页条数。</summary>
    public int Count { get; init; } = 8;

    /// <summary>搜索请求超时秒数。</summary>
    public int TimeoutSeconds { get; init; } = 15;
}
