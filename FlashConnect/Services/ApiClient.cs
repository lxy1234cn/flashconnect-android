using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FlashConnect.Models;
using FlashConnect.Services.Auth;

namespace FlashConnect.Services;

public class ApiClient
{
    private readonly HttpClient _http;
    private readonly IAuthStateService _auth;

    private const string BaseUrl = "https://api.example.com";

    public ApiClient(IAuthStateService auth)
        : this(auth, handler: null)
    {
    }

    public ApiClient(IAuthStateService auth, HttpMessageHandler? handler)
    {
        _auth = auth;

        _http = handler is null
            ? new HttpClient
            {
                BaseAddress = new Uri(BaseUrl),
                Timeout = TimeSpan.FromSeconds(15)
            }
            : new HttpClient(handler, disposeHandler: false)
            {
                BaseAddress = new Uri(BaseUrl),
                Timeout = TimeSpan.FromSeconds(15)
            };
    }

    // ===== 公开 API =====

    public async Task<ApiResponse<string>?> LoginAsync(
        string username, string password)
    {
        var body = new LoginRequest { Username = username, Password = password };
        var json = JsonContent.Create(body);
        var resp = await _http.PostAsync("/api/auth/login", json);
        return await resp.Content.ReadFromJsonAsync<ApiResponse<string>>();
    }

    public async Task<ApiResponse<string>?> RegisterAsync(
        string username, string password)
    {
        var body = new RegisterRequest { Username = username, Password = password };
        var json = JsonContent.Create(body);
        var resp = await _http.PostAsync("/api/auth/register", json);
        return await resp.Content.ReadFromJsonAsync<ApiResponse<string>>();
    }

    public async Task<ApiResponse?> ForgotPasswordAsync(string email)
    {
        var body = new ForgotPasswordRequest { Email = email };
        var json = JsonContent.Create(body);
        var resp = await _http.PostAsync("/api/auth/forgot-password", json);
        return await resp.Content.ReadFromJsonAsync<ApiResponse>();
    }

    public async Task<ApiResponse?> ResetPasswordAsync(
        string email, string code, string newPassword)
    {
        var body = new ResetPasswordRequest
        {
            Email = email,
            Code = code,
            NewPassword = newPassword
        };
        var json = JsonContent.Create(body);
        var resp = await _http.PostAsync("/api/auth/reset-password", json);
        return await resp.Content.ReadFromJsonAsync<ApiResponse>();
    }

    public async Task<ApiResponse<List<PackageDto>>?> GetPackagesAsync()
    {
        var resp = await _http.GetAsync("/api/packages");
        return await resp.Content.ReadFromJsonAsync<ApiResponse<List<PackageDto>>>();
    }

    public async Task<ApiResponse<AppVersionResponse>?> GetAppVersionAsync(
        CancellationToken cancellationToken = default)
    {
        using var resp = await _http.GetAsync(
            "/api/app/version", cancellationToken);

        if (!resp.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"版本接口返回 HTTP {(int)resp.StatusCode}",
                inner: null,
                statusCode: resp.StatusCode);
        }

        return await resp.Content
            .ReadFromJsonAsync<ApiResponse<AppVersionResponse>>(
                cancellationToken);
    }

    // ===== 受保护 API =====

    public Task<ApiResponse<AccountDto>?> GetProfileAsync()
        => SendAuthorizedAsync<AccountDto>(HttpMethod.Get, "/api/user/profile");

    public Task<ApiResponse<SubscriptionResponse>?> GetSubscriptionAsync()
        => SendAuthorizedAsync<SubscriptionResponse>(
            HttpMethod.Get, "/api/user/subscription");

    public Task<ApiResponse<List<VpnNodeDto>>?> GetNodesAsync(
        string? vpsServerId = null)
    {
        var url = vpsServerId != null
            ? $"/api/nodes?vpsServerId={vpsServerId}"
            : "/api/nodes";

        return SendAuthorizedAsync<List<VpnNodeDto>>(HttpMethod.Get, url);
    }

    /// <summary>获取可用 VPS 列表（不涉及槽位分配，App 启动时调用）</summary>
    public Task<ApiResponse<List<VpsNodeInfo>>?> GetAvailableNodesAsync()
        => SendAuthorizedAsync<List<VpsNodeInfo>>(
            HttpMethod.Get, "/api/nodes/available");

    /// <summary>心跳（每 15 秒调用，保持槽位活跃）</summary>
    public Task<bool> HeartbeatAsync(string slotId)
    {
        var body = JsonContent.Create(new HeartbeatRequest { SlotId = slotId });
        return SendAuthorizedBoolAsync(
            HttpMethod.Post, "/api/nodes/heartbeat", body);
    }

    /// <summary>释放指定槽位（断开连接或切换节点时调用）</summary>
    public Task<bool> ReleaseSlotAsync(string slotId)
    {
        var body = JsonContent.Create(new ReleaseSlotRequest { SlotId = slotId });
        return SendAuthorizedBoolAsync(
            HttpMethod.Post, "/api/nodes/release", body);
    }

    public Task<ApiResponse<string>?> CreateOrderAsync(string packageId)
    {
        var content = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("packageId", packageId)
        });

        return SendAuthorizedAsync<string>(
            HttpMethod.Post, "/api/pay/create", content);
    }

    // ===== 请求辅助 =====

    private async Task<ApiResponse<T>?> SendAuthorizedAsync<T>(
        HttpMethod method,
        string url,
        HttpContent? content = null)
    {
        var snapshot = _auth.Snapshot;

        using var request = CreateAuthorizedRequest(
            method, url, content, snapshot.Token);

        using var response = await _http.SendAsync(request);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await _auth.HandleUnauthorizedAsync(snapshot.Epoch);
            return null;
        }

        var api = await response.Content
            .ReadFromJsonAsync<ApiResponse<T>>();

        if (api?.Code == 401)
        {
            await _auth.HandleUnauthorizedAsync(snapshot.Epoch);
            return null;
        }

        return api;
    }

    private async Task<bool> SendAuthorizedBoolAsync(
        HttpMethod method,
        string url,
        HttpContent? content = null)
    {
        var snapshot = _auth.Snapshot;

        using var request = CreateAuthorizedRequest(
            method, url, content, snapshot.Token);

        using var response = await _http.SendAsync(request);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await _auth.HandleUnauthorizedAsync(snapshot.Epoch);
            return false;
        }

        ApiResponse? api = null;
        try
        {
            api = await response.Content.ReadFromJsonAsync<ApiResponse>();
        }
        catch
        {
            // 非 JSON 响应保持原 IsSuccessStatusCode 语义。
        }

        if (api?.Code == 401)
        {
            await _auth.HandleUnauthorizedAsync(snapshot.Epoch);
            return false;
        }

        return response.IsSuccessStatusCode;
    }

    private static HttpRequestMessage CreateAuthorizedRequest(
        HttpMethod method,
        string url,
        HttpContent? content,
        string? token)
    {
        var request = new HttpRequestMessage(method, url)
        {
            Content = content
        };

        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }
}
