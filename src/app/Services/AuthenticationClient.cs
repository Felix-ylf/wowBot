using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net.Http.Headers;

namespace cn.felix.wowBot.Client.Services;

public sealed class AuthenticationClient : IDisposable
{
    private readonly HttpClient _http;
    public AuthenticationClient() : this(new HttpClient()) { }
    public AuthenticationClient(HttpClient http) => _http = http;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SavedLogin? _login;
    private string? _root;
    public string? AccessToken => _login?.Tokens.AccessToken;
    public event Action<string?>? LoginChanged;
    private sealed record SavedLogin(string User, cn.felix.wowBot.Model.Authentication.TokenResponse Tokens);
    private static string CredentialPath(string root) => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "wowBot", "sessions",
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(root))) + ".dat");
    private void Save()
    {
        var path = CredentialPath(_root!);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var bytes = System.Security.Cryptography.ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(_login), null,
            System.Security.Cryptography.DataProtectionScope.CurrentUser);
        var temp = path + "." + Guid.NewGuid() + ".tmp";
        try { System.IO.File.WriteAllBytes(temp, bytes); System.IO.File.Move(temp, path, true); }
        finally { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); }
    }
    private void Clear()
    {
        if (_root is not null) System.IO.File.Delete(CredentialPath(_root));
        _login = null;
        LoginChanged?.Invoke(null);
    }
    private async Task<string?> EnsureAsync(string baseUrl, CancellationToken ct, string? rejected = null)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var root = ValidateBaseUrl(baseUrl);
            if (_root != root || _login is null)
            {
                _root = root;
                _login = null;
                LoginChanged?.Invoke(null);
                var path = CredentialPath(root);
                if (System.IO.File.Exists(path))
                {
                    try { _login = JsonSerializer.Deserialize<SavedLogin>(System.Security.Cryptography.ProtectedData.Unprotect(
                        System.IO.File.ReadAllBytes(path), null, System.Security.Cryptography.DataProtectionScope.CurrentUser)); }
                    catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or JsonException) { Clear(); }
                }
            }
            if (_login is null) return null;
            if (_login.Tokens.RefreshExpiresAtUtc <= DateTime.UtcNow) { Clear(); return null; }
            if (_login.Tokens.AccessExpiresAtUtc <= DateTime.UtcNow.AddMinutes(1) || rejected == AccessToken)
            {
                using var response = await _http.PostAsJsonAsync(root + "/api/auth/refresh", new { refreshToken = _login.Tokens.RefreshToken }, ct);
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) { Clear(); return null; }
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
                var tokens = await response.Content.ReadFromJsonAsync<cn.felix.wowBot.Model.Authentication.TokenResponse>(cancellationToken: ct)
                    ?? throw new InvalidOperationException("刷新响应为空。");
                _login = _login with { Tokens = tokens };
                Save();
            }
            return AccessToken;
        }
        finally { _gate.Release(); }
    }
    public async Task<string?> RestoreAsync(string baseUrl)
    {
        var token = await EnsureAsync(baseUrl, default);
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, ValidateBaseUrl(baseUrl) + "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            if (await EnsureAsync(baseUrl, default, token) is null) return null;
        }
        else if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        var user = _login?.User;
        LoginChanged?.Invoke(user);
        return user;
    }
    private async Task<HttpResponseMessage> SendAuthenticatedAsync(HttpClient client, HttpRequestMessage request,
        CancellationToken ct, HttpCompletionOption option = HttpCompletionOption.ResponseContentRead)
    {
        var root = _root!;
        var token = await EnsureAsync(root, ct) ?? throw new InvalidOperationException("请重新登录。");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.SendAsync(request, option, ct);
        if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized) return response;
        response.Dispose();
        token = await EnsureAsync(root, ct, token) ?? throw new InvalidOperationException("登录已失效，请重新登录。");
        using var retry = new HttpRequestMessage(request.Method, request.RequestUri);
        retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (request.Content is not null)
        {
            retry.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync(ct));
            foreach (var header in request.Content.Headers) retry.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        response = await client.SendAsync(retry, option, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            await _gate.WaitAsync(ct);
            try { if (AccessToken == token) Clear(); } finally { _gate.Release(); }
        }
        return response;
    }

    public async Task<T> PostAsync<T>(string baseUrl, string path, object body, CancellationToken cancellationToken = default)
    {
        await EnsureAsync(baseUrl, default);
        if (string.IsNullOrEmpty(AccessToken)) throw new InvalidOperationException("请先登录服务器，再提交数据。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ValidateBaseUrl(baseUrl)}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        request.Content = JsonContent.Create(body);
        // Separate timeout for large imports; ordinary reads keep their existing timeout.
        using var upload = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        using var response = await SendAuthenticatedAsync(upload, request, timeout.Token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: timeout.Token)
            ?? throw new InvalidOperationException("服务器返回了空响应。");
    }

    public async Task<cn.felix.wowBot.Model.Assistant.AssistantResponse> StreamAssistantAsync(
        string baseUrl, object body, Action<string> onText, CancellationToken ct)
    {
        await EnsureAsync(baseUrl, default);
        if (string.IsNullOrEmpty(AccessToken)) throw new InvalidOperationException("请先登录服务器。");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ValidateBaseUrl(baseUrl)}/api/assistant/chat");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        request.Content = JsonContent.Create(body);
        using var response = await SendAuthenticatedAsync(_http, request, ct, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new System.IO.StreamReader(stream);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var json = JsonDocument.Parse(line);
            var root = json.RootElement;
            switch (root.GetProperty("type").GetString())
            {
                case "delta": onText(root.GetProperty("text").GetString() ?? ""); break;
                case "error": throw new InvalidOperationException(root.GetProperty("text").GetString());
                case "done": return root.GetProperty("response").Deserialize<cn.felix.wowBot.Model.Assistant.AssistantResponse>()
                    ?? throw new InvalidOperationException("服务器返回了空回答。");
            }
        }
        throw new InvalidOperationException("回答传输中断，请重试。");
    }

    public async Task<T> GetAsync<T>(string baseUrl, string path, CancellationToken cancellationToken = default)
    {
        await EnsureAsync(baseUrl, default);
        if (string.IsNullOrEmpty(AccessToken)) throw new InvalidOperationException("请先登录服务器，再查看拍卖行数据。");
        var root = ValidateBaseUrl(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{root}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var response = await SendAuthenticatedAsync(_http, request, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("服务器返回了空响应。");
    }

    public async Task DeleteAsync(string baseUrl, string path, object body, CancellationToken cancellationToken = default)
    {
        await EnsureAsync(baseUrl, default);
        if (string.IsNullOrEmpty(AccessToken)) throw new InvalidOperationException("请先登录服务器，再删除拍卖行数据。");
        var root = ValidateBaseUrl(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{root}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        request.Content = JsonContent.Create(body);
        using var response = await SendAuthenticatedAsync(_http, request, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
    }

    public async Task<string> LoginAsync(string baseUrl, string code, string password)
    {
        var root = ValidateBaseUrl(baseUrl);
        using var response = await _http.PostAsJsonAsync($"{root}/api/auth/login", new { code, password });
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadError(response));
        await _gate.WaitAsync();
        try
        {
            var tokens = await response.Content.ReadFromJsonAsync<cn.felix.wowBot.Model.Authentication.TokenResponse>()
                ?? throw new InvalidOperationException("登录响应为空。");
            _root = root;
            _login = new SavedLogin(code, tokens);
            Save();
            LoginChanged?.Invoke(code);
        }
        finally { _gate.Release(); }
        return code;
    }

    public async Task LogoutAsync(string baseUrl)
    {
        if (await EnsureAsync(baseUrl, default) is null) return;
        var root = ValidateBaseUrl(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{root}/api/auth/logout");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var response = await SendAuthenticatedAsync(_http, request, default);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
            throw new InvalidOperationException(await ReadError(response));
        await _gate.WaitAsync();
        try { Clear(); } finally { _gate.Release(); }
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
