namespace FlashConnect.Services.Auth;

/// <summary>
/// 不可变认证快照。Epoch 每次认证状态变化递增，用于识别迟到的 401。
/// </summary>
public sealed record AuthSnapshot(
    AuthStatus Status,
    string? Token,
    DateTimeOffset? ExpiresAt,
    long Epoch);
