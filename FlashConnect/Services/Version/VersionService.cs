using System.Text.Json;
using FlashConnect.Models;

namespace FlashConnect.Services.Version;

public sealed class VersionService : IVersionService
{
    public static readonly TimeSpan DefaultTimeout =
        TimeSpan.FromSeconds(4);

    private readonly ApiClient _api;
    private readonly Func<string> _currentVersionProvider;
    private readonly Action<string>? _log;
    private readonly TimeSpan _timeout;

    public VersionService(
        ApiClient api,
        Func<string> currentVersionProvider,
        Action<string>? log = null,
        TimeSpan? timeout = null)
    {
        _api = api;
        _currentVersionProvider = currentVersionProvider;
        _log = log;
        _timeout = timeout ?? DefaultTimeout;

        if (_timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(
                nameof(timeout), "版本检查超时必须大于 0");
    }

    public async Task<VersionCheckResult> CheckAsync(
        CancellationToken cancellationToken = default)
    {
        string currentText;

        try
        {
            currentText = _currentVersionProvider() ?? "";
        }
        catch (Exception ex)
        {
            Log($"读取客户端版本失败: {ex.Message}");
            return VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                "",
                "读取客户端版本失败");
        }

        Log($"版本检查开始，当前版本 {currentText}");

        if (!SemanticVersion.TryParse(currentText, out var currentVersion))
        {
            var failure = VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                currentText,
                "客户端版本格式无效");
            LogResult(failure);
            return failure;
        }

        // 只取消本次版本请求，不影响共享 HttpClient 的其他请求。
        using var timeoutCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        try
        {
            var response = await _api.GetAppVersionAsync(timeoutCts.Token);

            if (response is null)
            {
                var failure = VersionCheckResult.Failure(
                    VersionCheckStatus.InvalidResponse,
                    currentText,
                    "版本响应为空");
                LogResult(failure);
                return failure;
            }

            Log(
                $"版本接口响应: code={response.Code}, " +
                $"version={response.Data?.Version ?? ""}");

            if (response.Code != 200)
            {
                var failure = VersionCheckResult.Failure(
                    VersionCheckStatus.BusinessError,
                    currentText,
                    string.IsNullOrWhiteSpace(response.Msg)
                        ? "服务端业务错误"
                        : response.Msg);
                LogResult(failure);
                return failure;
            }

            if (response.Data is null)
            {
                var failure = VersionCheckResult.Failure(
                    VersionCheckStatus.InvalidResponse,
                    currentText,
                    "版本数据为空");
                LogResult(failure);
                return failure;
            }

            var result = VersionCheckEvaluator.Evaluate(
                currentText, currentVersion, response.Data);
            LogResult(result);
            return result;
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            var failure = VersionCheckResult.Failure(
                VersionCheckStatus.Timeout,
                currentText,
                "版本检查超时");
            LogResult(failure);
            return failure;
        }
        catch (OperationCanceledException)
        {
            // 调用方主动取消，保持取消语义。
            throw;
        }
        catch (HttpRequestException ex)
        {
            var status = ex.StatusCode.HasValue
                ? VersionCheckStatus.HttpError
                : VersionCheckStatus.NetworkError;
            var message = ex.StatusCode.HasValue
                ? $"版本接口 HTTP {(int)ex.StatusCode.Value}"
                : "网络连接失败";
            Log($"{message}: {ex.Message}");
            return VersionCheckResult.Failure(
                status, currentText, message);
        }
        catch (JsonException ex)
        {
            Log($"版本响应解析失败: {ex.Message}");
            return VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                currentText,
                "版本响应解析失败");
        }
        catch (NotSupportedException ex)
        {
            Log($"版本响应类型不支持: {ex.Message}");
            return VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                currentText,
                "版本响应解析失败");
        }
        catch (Exception ex)
        {
            Log($"版本检查异常: {ex.Message}");
            return VersionCheckResult.Failure(
                VersionCheckStatus.InvalidResponse,
                currentText,
                "版本检查失败");
        }
    }

    private void LogResult(VersionCheckResult result)
    {
        if (result.IsFailure)
        {
            Log($"版本检查失败: {result.Status} {result.ErrorMessage}");
            return;
        }

        if (result.UpdateKind == UpdateKind.None)
        {
            Log($"版本检查完成: 无需更新 ({result.CurrentVersion})");
            return;
        }

        Log(
            $"版本检查完成: {result.UpdateKind} " +
            $"{result.CurrentVersion} -> {result.LatestVersion}");
    }

    private void Log(string message)
    {
        try
        {
            _log?.Invoke(message);
        }
        catch
        {
            // 日志失败不能影响版本检查。
        }
    }
}
