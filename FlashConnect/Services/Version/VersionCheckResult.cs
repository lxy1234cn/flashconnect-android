namespace FlashConnect.Services.Version;

public enum VersionCheckStatus
{
    Success,
    Timeout,
    NetworkError,
    HttpError,
    InvalidResponse,
    BusinessError
}

public enum UpdateKind
{
    None,
    Optional,
    Forced
}

/// <summary>
/// 版本检查结果。失败状态保留原因，调用方不得把所有失败都当成“无需更新”。
/// </summary>
public sealed class VersionCheckResult
{
    public VersionCheckStatus Status { get; init; }

    public UpdateKind UpdateKind { get; init; }

    public string CurrentVersion { get; init; } = "";

    public string LatestVersion { get; init; } = "";

    public string DownloadUrl { get; init; } = "";

    /// <summary>服务端当前没有更新说明字段；保留空字符串供页面显示占位。</summary>
    public string UpdateNotes { get; init; } = "";

    public string? ErrorMessage { get; init; }

    public bool IsUpdateAvailable =>
        Status == VersionCheckStatus.Success &&
        UpdateKind != UpdateKind.None;

    public bool IsFailure => Status != VersionCheckStatus.Success;

    public static VersionCheckResult None(
        string currentVersion,
        string latestVersion)
        => new()
        {
            Status = VersionCheckStatus.Success,
            UpdateKind = UpdateKind.None,
            CurrentVersion = currentVersion,
            LatestVersion = latestVersion
        };

    public static VersionCheckResult Update(
        UpdateKind kind,
        string currentVersion,
        string latestVersion,
        string downloadUrl,
        string updateNotes = "")
        => new()
        {
            Status = VersionCheckStatus.Success,
            UpdateKind = kind,
            CurrentVersion = currentVersion,
            LatestVersion = latestVersion,
            DownloadUrl = downloadUrl,
            UpdateNotes = updateNotes
        };

    public static VersionCheckResult Failure(
        VersionCheckStatus status,
        string currentVersion,
        string message)
        => new()
        {
            Status = status,
            UpdateKind = UpdateKind.None,
            CurrentVersion = currentVersion,
            ErrorMessage = message
        };
}
