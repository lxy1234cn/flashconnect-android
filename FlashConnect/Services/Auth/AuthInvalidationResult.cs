namespace FlashConnect.Services.Auth;

public sealed record AuthInvalidationResult(
    bool Handled,
    bool CleanupFailed,
    long Epoch)
{
    public static AuthInvalidationResult Stale(long epoch)
        => new(false, false, epoch);

    public static AuthInvalidationResult Ignored(long epoch)
        => new(false, false, epoch);
}
