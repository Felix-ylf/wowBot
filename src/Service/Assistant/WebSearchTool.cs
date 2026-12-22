using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;

namespace cn.felix.wowBot.Service.Assistant;

/// <summary>
/// 第三方通用网页搜索工具，封装博查（Bocha）Web Search API。
/// 模型仅在需要实时/外部信息时调用；普通知识问答不触发。
/// 换模型时本工具与调用方式保持不变，仅后端搜索服务商可在配置中调整。
/// </summary>
public sealed class WebSearchTool(AssistantSql sql, IHttpClientFactory httpClientFactory, AssistantSearchOptions options)
{
    private const string HttpClientName = "assistant-search";

    [Description("联网搜索公开网页，返回标题、链接与摘要。用于天气、新闻、最新行情、版本公告、模型知识截止后未知事实等需要实时外部信息的问题；已有的常识、写作、代码、概念解释等不需要调用。引用结论时尽量附带来源链接。")]
    public async Task<object> SearchAsync(string query, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
            return new { Success = false, error = "联网搜索未启用。" };
        if (string.IsNullOrWhiteSpace(options.ApiKey))
            return new { Success = false, error = "联网搜索未配置 ApiKey。" };
        if (string.IsNullOrWhiteSpace(query))
            return new { Success = false, error = "搜索词不能为空。" };

        var trimmedQuery = query.Trim();
        var client = httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds <= 0 ? 15 : options.TimeoutSeconds);
        var count = Math.Clamp(options.Count <= 0 ? 8 : options.Count, 1, 20);

        using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {options.ApiKey}");
        var payload = new
        {
            query = trimmedQuery,
            summary = true,
            freshness = "noLimit",
            count
        };
        request.Content = JsonContent.Create(payload);

        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new { Success = false, error = $"搜索服务返回 {(int)response.StatusCode}，请稍后重试或检查 ApiKey 与额度。" };

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var results = new List<object>();

        if (doc.RootElement.TryGetProperty("data", out var data)
            && data.TryGetProperty("webPages", out var webPages)
            && webPages.TryGetProperty("value", out var arr)
            && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var title = TryGetString(item, "name");
                var url = TryGetString(item, "url");
                var summary = TryGetString(item, "summary");
                var site = TryGetString(item, "siteName");
                if (string.IsNullOrWhiteSpace(url) && string.IsNullOrWhiteSpace(title)) continue;

                var source = string.IsNullOrWhiteSpace(title) ? url : $"{title}：{url}";
                if (!string.IsNullOrWhiteSpace(site)) source = $"[{site}] {source}";
                sql.Sources.Add($"[网页] {source}");

                results.Add(new { title, url, summary, site });
                if (results.Count >= count) break;
            }
        }

        return new
        {
            Success = true,
            Query = trimmedQuery,
            Results = results,
            Note = "结论需结合以下公开来源；引用关键信息时附带链接。搜索结果为空表示本次未检索到相关网页，不可据此编造事实。"
        };
    }

    private static string TryGetString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
