using FlashConnect.Models;

namespace FlashConnect.Services.Version;

/// <summary>
/// 将服务端 /api/app/version 的明确字段转换为客户端更新结果。
/// 服务端契约只有 version、downloadUrl、forceUpdate；没有更新说明字段。
/// </summary>
public static class VersionCheckEvaluator
{
    public static VersionCheckResult Evaluate(
        string currentVersionText,
        SemanticVersion currentVersion,
        AppVersionResponse? data)
    {
        if (data is null)
        {
            return VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                currentVersionText,
                "版本响应为空");
        }

        if (!SemanticVersion.TryParse(data.Version, out var latestVersion))
        {
            return VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                currentVersionText,
                "服务端版本格式无效");
        }

        var latestText = data.Version.Trim();

        // 服务端版本不高于当前版本时，forceUpdate 不生效。
        if (latestVersion.CompareTo(currentVersion) <= 0)
            return VersionCheckResult.None(currentVersionText, latestText);

        var kind = data.ForceUpdate
            ? UpdateKind.Forced
            : UpdateKind.Optional;
        var downloadUrl = (data.DownloadUrl ?? "").Trim();

        if (!UpdatePagePolicy.IsValidDownloadUrl(downloadUrl))
        {
            // 强制更新已经由版本和 forceUpdate 确认，不能因为下载地址
            // 异常就放行；页面会显示地址错误，且不允许跳过。
            if (kind == UpdateKind.Forced)
            {
                return VersionCheckResult.Update(
                    UpdateKind.Forced,
                    currentVersionText,
                    latestText,
                    "");
            }

            return VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                currentVersionText,
                "下载地址无效");
        }

        return VersionCheckResult.Update(
            kind,
            currentVersionText,
            latestText,
            downloadUrl);
    }
}
