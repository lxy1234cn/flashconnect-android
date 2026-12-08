using Microsoft.Maui.Storage;

namespace FlashConnect.Services.Auth;

public sealed class SecureTokenStore : ITokenStore
{
    public const string Key = "auth_token";

    public Task<string?> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return SecureStorage.Default.GetAsync(Key);
    }

    public async Task WriteAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await SecureStorage.Default.SetAsync(Key, token);
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SecureStorage.Default.Remove(Key);
        return Task.CompletedTask;
    }
}
