using FlashConnect.Services.Auth;
using FlashConnect.Services.Navigation;
using FlashConnect.Services.Version;

namespace FlashConnect.Services.Startup;

public sealed class StartupCoordinator : IStartupCoordinator
{
    private readonly object _lock = new();
    private Task<StartupOutcome>? _task;
    private StartupOutcome? _lastOutcome;

    private readonly IVersionService _version;
    private readonly IAuthStateService _auth;
    private readonly IAppNavigationCoordinator _navigation;
    private readonly IUpdatePagePresenter _updatePresenter;
    private readonly IStartupHost _host;
    private readonly Action<string>? _log;

    public StartupCoordinator(
        IVersionService version,
        IAuthStateService auth,
        IAppNavigationCoordinator navigation,
        IUpdatePagePresenter updatePresenter,
        IStartupHost host,
        Action<string>? log = null)
    {
        _version = version;
        _auth = auth;
        _navigation = navigation;
        _updatePresenter = updatePresenter;
        _host = host;
        _log = log;
    }

    public Task<StartupOutcome> StartAsync(
        CancellationToken cancellationToken = default)
    {
        Task<StartupOutcome> task;

        lock (_lock)
        {
            if (_task is { IsCompleted: true } &&
                _lastOutcome == StartupOutcome.Failed)
            {
                // 意外失败允许下一次显式调用重试；成功/强制更新/
                // 用户取消登录不重新执行完整启动流程。
                _task = null;
            }

            if (_task is { IsCompleted: false })
            {
                Log("启动任务已在进行，复用现有启动任务");
            }
            else if (_task is { IsCompleted: true })
            {
                Log("启动已完成，复用现有启动结果");
            }

            _task ??= RunAsync();
            task = _task;
        }

        return cancellationToken.CanBeCanceled
            ? task.WaitAsync(cancellationToken)
            : task;
    }

    private async Task<StartupOutcome> RunAsync()
    {
        StartupOutcome outcome;

        try
        {
            outcome = await RunCoreAsync();
        }
        catch (Exception ex)
        {
            Log($"启动流程异常: {ex}");
            outcome = StartupOutcome.Failed;
            await TryShowMessageAsync("启动失败，请重新打开应用");
        }

        lock (_lock)
        {
            _lastOutcome = outcome;
        }

        return outcome;
    }

    private async Task<StartupOutcome> RunCoreAsync()
    {
        Log("Startup 开始");

        VersionCheckResult? versionResult = null;

        try
        {
            versionResult = await _version.CheckAsync();
        }
        catch (Exception ex)
        {
            Log($"版本检查异常，按安全策略继续启动: {ex.Message}");
        }

        if (versionResult is not null)
        {
            Log(
                $"版本检查结果: {versionResult.Status}, " +
                $"update={versionResult.UpdateKind}");

            if (versionResult.IsUpdateAvailable)
            {
                UpdatePromptResult updateResult;

                try
                {
                    updateResult = await _updatePresenter.ShowAsync(
                        versionResult);
                }
                catch (Exception ex)
                {
                    Log($"更新页面展示异常: {ex}");
                    await TryShowMessageAsync("更新页面无法显示");
                    return StartupOutcome.Failed;
                }

                if (versionResult.UpdateKind == UpdateKind.Forced)
                {
                    // 强制更新页正常不会返回。若返回（例如 Push 失败），
                    // 也不能进入登录页或主界面。
                    Log("强制更新页面已返回，停止启动");
                    await TryShowMessageAsync("需要更新后才能继续使用");
                    return StartupOutcome.ForcedUpdate;
                }

                if (updateResult == UpdatePromptResult.Failed)
                {
                    Log("可选更新页面展示失败，停止启动");
                    await TryShowMessageAsync("更新页面无法显示");
                    return StartupOutcome.Failed;
                }

                Log("可选更新已关闭，继续启动");
            }
            else if (versionResult.IsFailure)
            {
                Log(
                    $"版本检查失败，按安全策略继续启动: " +
                    $"{versionResult.Status} {versionResult.ErrorMessage}");
            }
        }

        var authInitialized = true;

        try
        {
            Log("认证初始化开始");
            await _auth.InitializeAsync();
        }
        catch (Exception ex)
        {
            authInitialized = false;
            Log($"认证初始化失败，按未认证处理: {ex.Message}");
        }

        var authenticated = authInitialized && _auth.IsAuthenticated;
        Log(
            $"认证初始化完成: " +
            $"{(authenticated ? "已认证" : "未认证")}");

        if (authenticated)
        {
            if (!await TryShowMainAsync())
                return StartupOutcome.Failed;

            Log("启动完成，进入主界面");
            return StartupOutcome.Completed;
        }

        LoginFlowResult loginResult;

        try
        {
            Log("未认证，展示登录页");
            loginResult = await _navigation.ShowLoginAsync();
        }
        catch (Exception ex)
        {
            Log($"登录导航异常: {ex}");
            await TryShowMessageAsync("登录页面无法打开");
            return StartupOutcome.Failed;
        }

        if (loginResult == LoginFlowResult.Success)
        {
            if (!_auth.IsAuthenticated)
            {
                Log("登录流程报告成功，但认证状态未生效");
                await TryShowMessageAsync("登录状态异常，请重新打开应用");
                return StartupOutcome.Failed;
            }

            if (!await TryShowMainAsync())
                return StartupOutcome.Failed;

            Log("登录成功，启动完成，进入主界面");
            return StartupOutcome.Completed;
        }

        Log($"登录未完成: {loginResult}");

        if (loginResult == LoginFlowResult.Cancelled)
        {
            await TryShowMessageAsync("登录已取消，请重新打开应用");
            return StartupOutcome.LoginCancelled;
        }

        await TryShowMessageAsync("登录失败，请重新打开应用");
        return StartupOutcome.Failed;
    }

    private async Task<bool> TryShowMainAsync()
    {
        try
        {
            await _host.ShowMainAsync();
            return true;
        }
        catch (Exception ex)
        {
            Log($"进入主界面失败: {ex}");
            await TryShowMessageAsync("主界面无法打开");
            return false;
        }
    }

    private async Task TryShowMessageAsync(string message)
    {
        try
        {
            await _host.ShowStartupMessageAsync(message);
        }
        catch (Exception ex)
        {
            Log($"启动状态提示失败: {ex.Message}");
        }
    }

    private void Log(string message)
    {
        try
        {
            _log?.Invoke(message);
        }
        catch
        {
            // 日志失败不能影响启动流程。
        }
    }
}
