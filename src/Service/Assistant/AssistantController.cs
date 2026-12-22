using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using cn.felix.wowBot.Model.Assistant;

namespace cn.felix.wowBot.Service.Assistant;

[ApiController]
[Route("api/assistant")]
public sealed class AssistantController(AssistantService service, IServiceProvider services, ILogger<AssistantController> logger, AssistantAudioOptions audioOptions) : ControllerBase
{
    [HttpGet("capabilities")]
    public AssistantCapabilities Capabilities() => new(3, services.GetService<IChatClient>() is not null,
        services.GetService<IChatClient>() is null ? "尚未配置模型。" : "助手已就绪",
        audioOptions.Enabled && services.GetService<IChatClient>() is not null);

    [HttpPost("chat")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<IActionResult> Chat(AssistantRequest request, CancellationToken ct)
    {
        if (request.Messages is null || request.Messages.Count is < 1 or > 20
            || request.Messages.Any(m => m is null || m.Role is not ("user" or "assistant") || m.Text is null || (string.IsNullOrWhiteSpace(m.Text) && m.Audio is null) || m.Text.Length > (m.Role == "user" ? 4000 : 24000))
            || request.Messages.Sum(m => m.Text.Length) > 24000 || request.Messages[^1].Role != "user")
            return BadRequest(new { error = "对话须以用户问题结束，最多 20 条、用户消息每条 4000 字，总计 24000 字。" });
        var audioMessages = request.Messages.Where(m => m.Audio is not null).ToArray();
        if (audioMessages.Length > 0 && !audioOptions.Enabled)
            return BadRequest(new { error = "当前模型未启用音频输入，请使用文字或配置支持音频的模型。" });
        if (audioMessages.Any(m => m.Role != "user" || !audioOptions.IsValid(m.Audio!))
            || audioMessages.Sum(m => (long)m.Audio!.Data.Length) > AssistantAudioOptions.MaxHistoryBytes)
            return BadRequest(new { error = "音频须为 16kHz 单声道 16 位 PCM WAV，单条 0.1–60 秒，每次最多携带三分钟音频。" });
        var client = services.GetService<IChatClient>();
        if (client is null) return StatusCode(503, new { error = "尚未配置 AI 模型，请在服务端 appsettings.json 中配置并启用 Assistant。" });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(180));
        async Task WriteEvent(object value)
        {
            await Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(value) + "\n", ct);
            await Response.Body.FlushAsync(ct);
        }
        Response.ContentType = "application/x-ndjson";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";
        try
        {
            var answer = await service.ReplyAsync(client, request, timeout.Token,
                text => WriteEvent(new { type = "delta", text }));
            await WriteEvent(new { type = "done", response = answer });
            return new EmptyResult();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { await WriteEvent(new { type = "error", text = "助手查询超时，请缩小问题范围后重试。" }); return new EmptyResult(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { logger.LogError(ex, "Assistant request failed"); await WriteEvent(new { type = "error", text = "助手暂时无法完成查询，请稍后重试。" }); return new EmptyResult(); }
    }
}

