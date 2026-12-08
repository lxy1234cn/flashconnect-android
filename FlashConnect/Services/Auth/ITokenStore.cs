namespace FlashConnect.Services.Auth;

/// <summary>
/// Token 存储抽象；生产实现使用 SecureStorage，测试使用 fake。
/// </summary>
public interface ITokenStore
{
    Task<string?> ReadAsync(CancellationToken cancellationToken = default);

    Task WriteAsync(string token, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
