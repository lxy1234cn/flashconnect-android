using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using FlashConnect.Services;
using FlashConnect.Services.Auth;
using FlashConnect.Views;

namespace FlashConnect.Services.Navigation;

public sealed class AppNavigationCoordinator : IAppNavigationCoordinator
{
    private sealed class LoginSession
    {
        public TaskCompletionSource<LoginFlowResult> Tcs { get; }
        public LoginPage? Page;
        public bool Pushed;
        public int CompletionStarted;
        public int CompletionRaised;
        public LoginCompletedHandler? CompletedHandler;
        public EventHandler? DisappearingHandler;

        public LoginSession(TaskCompletionSource<LoginFlowResult> tcs)
        {
            Tcs = tcs;
        }
    }

    private readonly IServiceProvider _services;
    private readonly IAuthStateService _auth;
    private readonly object _loginLock = new();

    private Task<LoginFlowResult>? _loginTask;
    private LoginSession? _loginSession;
    private LoginPage? _residualLoginPage;

    public AppNavigationCoordinator(
        IServiceProvider services,
        IAuthStateService auth)
    {
        _services = services;
        _auth = auth;

        // App 级单例，订阅整个进程生命周期。
        _auth.AuthenticationRequired += OnAuthenticationRequired;
    }

    private void OnAuthenticationRequired(long invalidationEpoch)
    {
        if (!_auth.IsAuthenticationRequiredCurrent(invalidationEpoch))
            return;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                // 主线程等待期间状态可能已变化，再校验一次。
                if (!_auth.IsAuthenticationRequiredCurrent(invalidationEpoch))
                    return;

                await ShowLoginAsync();
            }
            catch (Exception ex)
            {
                FileLogger.Write(
                    "NAV", $"处理登录导航失败: {ex}", LogLevel.Error);
            }
        });
    }

    public async Task<LoginFlowResult> ShowLoginAsync()
    {
        Task<LoginFlowResult>? reusable;

        lock (_loginLock)
        {
            reusable = GetReusableTaskLocked();
        }

        if (reusable != null)
            return await reusable;

        if (!await TryCloseStaleLoginAsync())
            return LoginFlowResult.Failed;

        Task<LoginFlowResult> task;

        lock (_loginLock)
        {
            reusable = GetReusableTaskLocked();

            if (reusable != null)
            {
                task = reusable;
            }
            else
            {
                var session = new LoginSession(
                    new TaskCompletionSource<LoginFlowResult>(
                        TaskCreationOptions.RunContinuationsAsynchronously));

                _loginSession = session;
                _loginTask = session.Tcs.Task;

                _ = RunLoginAsync(session);
                task = session.Tcs.Task;
            }
        }

        return await task;
    }

    private Task<LoginFlowResult>? GetReusableTaskLocked()
    {
        if (_loginSession == null)
            return null;

        if (!_loginSession.Tcs.Task.IsCompleted)
            return _loginTask;

        // 已完成但尚未清理：不复用，防御性清理。
        var stale = _loginSession;
        _loginSession = null;
        _loginTask = null;
        CleanupLoginSessionResources(stale);
        return null;
    }

    private async Task RunLoginAsync(LoginSession session)
    {
        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                session.Page = _services.GetRequiredService<LoginPage>();

                session.CompletedHandler = result =>
                    OnLoginCompleted(session, result);

                session.DisappearingHandler = (_, _) =>
                    OnLoginPageDisappearing(session);

                session.Page.LoginCompleted += session.CompletedHandler;
                session.Page.Disappearing += session.DisappearingHandler;

                // 直接 Push ContentPage，确保 Android 返回键由 LoginPage 接管。
                await Shell.Current.Navigation.PushModalAsync(session.Page);

                session.Pushed = true;
            });
        }
        catch (Exception ex)
        {
            FileLogger.Write("NAV", $"打开登录页失败: {ex}", LogLevel.Error);
            await FinishAsync(session, LoginFlowResult.Failed, closePage: false);
            return;
        }

        // Push 完成不代表登录完成；等待 LoginCompleted / 异常结束。
        await session.Tcs.Task;
    }

    private void OnLoginCompleted(
        LoginSession session,
        LoginFlowResult result)
    {
        if (Interlocked.Exchange(ref session.CompletionRaised, 1) == 1)
            return;

        _ = FinishAsync(session, result, closePage: true);
    }

    private void OnLoginPageDisappearing(LoginSession session)
    {
        if (Volatile.Read(ref session.CompletionStarted) == 1)
            return;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (Volatile.Read(ref session.CompletionStarted) == 1)
                return;

            var stillInStack = await MainThread.InvokeOnMainThreadAsync(
                () => Shell.Current.Navigation.ModalStack.Contains(session.Page));

            if (!stillInStack)
            {
                if (Interlocked.Exchange(ref session.CompletionRaised, 1) == 0)
                {
                    await FinishAsync(
                        session, LoginFlowResult.Failed, closePage: false);
                }
            }
            // 仍在 ModalStack：可能是 App 切后台或被子页覆盖，不处理。
        });
    }

    private async Task FinishAsync(
        LoginSession session,
        LoginFlowResult result,
        bool closePage)
    {
        if (Interlocked.Exchange(ref session.CompletionStarted, 1) == 1)
            return;

        var finalResult = result;
        LoginPage? residualPage = null;

        try
        {
            if (closePage && session.Pushed && session.Page != null)
            {
                var page = session.Page;

                var exists = await MainThread.InvokeOnMainThreadAsync(
                    () => Shell.Current.Navigation.ModalStack.Contains(page));

                var isTop = await MainThread.InvokeOnMainThreadAsync(
                    () => ReferenceEquals(
                        Shell.Current.Navigation.ModalStack.LastOrDefault(),
                        page));

                if (!exists)
                {
                    finalResult = result;
                }
                else if (isTop)
                {
                    try
                    {
                        await MainThread.InvokeOnMainThreadAsync(
                            () => Shell.Current.Navigation.PopModalAsync());
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Write(
                            "NAV", $"关闭登录页失败: {ex}", LogLevel.Error);
                        finalResult = LoginFlowResult.Failed;
                        residualPage = page;
                    }
                }
                else
                {
                    // 仍在栈中但不是顶部：不能关其他页面，不能报告成功/取消。
                    finalResult = LoginFlowResult.Failed;
                    residualPage = page;
                }
            }
        }
        finally
        {
            lock (_loginLock)
            {
                try
                {
                    if (residualPage != null)
                        _residualLoginPage = residualPage;

                    CleanupLoginSessionResources(session);

                    // 结果发布 + 任务引用清理在同一个锁内。
                    session.Tcs.TrySetResult(finalResult);
                }
                finally
                {
                    if (ReferenceEquals(_loginSession, session) &&
                        ReferenceEquals(_loginTask, session.Tcs.Task))
                    {
                        _loginSession = null;
                        _loginTask = null;
                    }
                }
            }
        }
    }

    public async Task<bool> TryCloseStaleLoginAsync()
    {
        var page = _residualLoginPage;
        if (page == null)
            return true;

        return await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var stack = Shell.Current.Navigation.ModalStack;

            if (!stack.Contains(page))
            {
                _residualLoginPage = null;
                return true;
            }

            if (!ReferenceEquals(stack.LastOrDefault(), page))
            {
                // 不是顶部：不关其他页面，保持残留。
                return false;
            }

            try
            {
                await Shell.Current.Navigation.PopModalAsync();
                _residualLoginPage = null;
                return true;
            }
            catch (Exception ex)
            {
                FileLogger.Write(
                    "NAV", $"关闭残留登录页失败: {ex}", LogLevel.Error);
                return false;
            }
        });
    }

    private static void CleanupLoginSessionResources(LoginSession session)
    {
        if (session.Page != null)
        {
            if (session.CompletedHandler != null)
                session.Page.LoginCompleted -= session.CompletedHandler;

            if (session.DisappearingHandler != null)
                session.Page.Disappearing -= session.DisappearingHandler;
        }

        session.Page = null;
        session.CompletedHandler = null;
        session.DisappearingHandler = null;
    }
}
