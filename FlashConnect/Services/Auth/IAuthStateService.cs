namespace FlashConnect.Services.Auth;

/// <summary>
/// AuthStateService 是 Token 的唯一所有者。ApiClient 只读取 Token 和上报 401。
/// </summary>
public delegate void AuthChangedHandler(AuthSnapshot snapshot);

public interface IAuthStateService
{
    AuthSnapshot Snapshot { get; }

    string? Token { get; }

    bool IsAuthenticated { get; }

    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task SignInAsync(string token, CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 处理受保护接口的 HTTP 401；必须传入请求发出时观察到的 Epoch。
    /// </summary>
    Task<AuthInvalidationResult> HandleUnauthorizedAsync(long observedEpoch);

    /// <summary>
    /// 接收方用事件携带的失效 Epoch 校验事件是否仍然有效。
    /// 只有 Status == Unauthenticated 且 Snapshot.Epoch == invalidationEpoch 才允许导航。
    /// </summary>
    bool IsAuthenticationRequiredCurrent(long invalidationEpoch);

    event AuthChangedHandler? AuthChanged;

    /// <summary>
    /// 401 导致的认证失效；参数是本次失效事务的 Epoch。
    /// 页面导航由应用级协调器负责，接收方必须先校验 IsAuthenticationRequiredCurrent。
    /// </summary>
    event Action<long>? AuthenticationRequired;
}
