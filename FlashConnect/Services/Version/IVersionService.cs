namespace FlashConnect.Services.Version;

public interface IVersionService
{
    Task<VersionCheckResult> CheckAsync(
        CancellationToken cancellationToken = default);
}
