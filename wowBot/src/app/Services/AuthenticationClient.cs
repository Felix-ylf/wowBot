using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net.Http.Headers;

namespace cn.felix.wowBot.Client.Services;

public sealed class AuthenticationClient : IDisposable
{
    private readonly HttpClient _http = new();
    public string? AccessToken { get; private set; }

    public async Task<T> PostAsync<T>(string baseUrl, string path, object body, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(AccessToken)) throw new InvalidOperationException("请先登录服务器，再提交数据。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ValidateBaseUrl(baseUrl)}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        request.Content = JsonContent.Create(body);
        // Separate timeout for large imports; ordinary reads keep their existing timeout.
        using var upload = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        using var response = await upload.SendAsync(request, timeout.Token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: timeout.Token)
            ?? throw new InvalidOperationException("服务器返回了空响应。");
    }

    public async Task<T> GetAsync<T>(string baseUrl, string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(AccessToken)) throw new InvalidOperationException("请先登录服务器，再查看拍卖行数据。");
        var root = ValidateBaseUrl(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{root}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("服务器返回了空响应。");
    }

    public async Task DeleteAsync(string baseUrl, string path, object body, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(AccessToken)) throw new InvalidOperationException("请先登录服务器，再删除拍卖行数据。");
        var root = ValidateBaseUrl(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{root}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        request.Content = JsonContent.Create(body);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
    }

    public async Task<string> LoginAsync(string baseUrl, string code, string password)
    {
        var root = ValidateBaseUrl(baseUrl);
        using var response = await _http.PostAsJsonAsync($"{root}/api/auth/login", new { code, password });
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        AccessToken = json.RootElement.GetProperty("accessToken").GetString()
            ?? throw new InvalidOperationException("登录响应缺少访问令牌。");
        return code;
    }

    public async Task LogoutAsync(string baseUrl)
    {
        if (string.IsNullOrEmpty(AccessToken)) return;
        var root = ValidateBaseUrl(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{root}/api/auth/logout");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
            throw new InvalidOperationException(await ReadError(response));
        AccessToken = null;
    }

    private static string ValidateBaseUrl(string value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("请先在设定中填写有效的服务器 API 地址（http 或 https）。");
        return uri.ToString().TrimEnd('/');
    }

    private static async Task<string> ReadError(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("error", out var error)) return error.GetString() ?? "请求失败。";
            if (json.RootElement.TryGetProperty("title", out var title)) return title.GetString() ?? "请求失败。";
        }
        catch (JsonException) { }
        return $"服务器请求失败（{(int)response.StatusCode}）。";
    }

    public void Dispose() => _http.Dispose();
}
