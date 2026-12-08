using FlashConnect.Services.Auth;
using FlashConnect.Services.Navigation;
using FlashConnect.Services.Startup;
using FlashConnect.Services.Version;

namespace FlashConnect.Tests;

public class StartupCoordinatorTests
{
    private static readonly VersionCheckResult NoUpdate =
        VersionCheckResult.None("1.1", "1.1");

    private static readonly VersionCheckResult OptionalUpdate =
        VersionCheckResult.Update(
            UpdateKind.Optional,
            "1.1",
            "1.2",
            "https://example.com/app.apk");

    private static readonly VersionCheckResult ForcedUpdate =
        VersionCheckResult.Update(
            UpdateKind.Forced,
            "1.1",
            "1.2",
            "https://example.com/app.apk");

    private static StartupCoordinator Create(
        FakeVersionService version,
        FakeAuthState auth,
        FakeNavigation navigation,
        FakeUpdatePresenter update,
        FakeHost host,
        List<string>? logs = null)
        => new(
            version,
            auth,
            navigation,
            update,
            host,
            message => logs?.Add(message));

    [Fact]
    public async Task NoUpdate_Authenticated_ShowsMain()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = true };
        var navigation = new FakeNavigation();
        var update = new FakeUpdatePresenter();
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, update, host).StartAsync();

        Assert.Equal(StartupOutcome.Completed, outcome);
        Assert.Equal(1, version.Calls);
        Assert.Equal(1, auth.InitializeCalls);
        Assert.Equal(0, navigation.Calls);
        Assert.Equal(0, update.Calls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task NoUpdate_Unauthenticated_ShowsLoginThenMain()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = false };
        var navigation = new FakeNavigation
        {
            Handler = () =>
            {
                auth.Authenticated = true;
                return Task.FromResult(LoginFlowResult.Success);
            }
        };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, new FakeUpdatePresenter(), host)
            .StartAsync();

        Assert.Equal(StartupOutcome.Completed, outcome);
        Assert.Equal(1, navigation.Calls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task OptionalUpdate_Skipped_Authenticated_Continues()
    {
        var version = new FakeVersionService { Result = OptionalUpdate };
        var auth = new FakeAuthState { Authenticated = true };
        var update = new FakeUpdatePresenter
        {
            Result = UpdatePromptResult.Completed
        };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, new FakeNavigation(), update, host)
            .StartAsync();

        Assert.Equal(StartupOutcome.Completed, outcome);
        Assert.Equal(1, update.Calls);
        Assert.Equal(1, host.MainCalls);
        Assert.Equal(0, update.FailureCount);
    }

    [Fact]
    public async Task OptionalUpdate_Skipped_Unauthenticated_ShowsLogin()
    {
        var version = new FakeVersionService { Result = OptionalUpdate };
        var auth = new FakeAuthState { Authenticated = false };
        var update = new FakeUpdatePresenter
        {
            Result = UpdatePromptResult.Completed
        };
        var navigation = new FakeNavigation
        {
            Handler = () =>
            {
                auth.Authenticated = true;
                return Task.FromResult(LoginFlowResult.Success);
            }
        };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, update, host).StartAsync();

        Assert.Equal(StartupOutcome.Completed, outcome);
        Assert.Equal(1, update.Calls);
        Assert.Equal(1, navigation.Calls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task ForcedUpdate_Does_Not_Enter_Main_Or_Login()
    {
        var version = new FakeVersionService { Result = ForcedUpdate };
        var auth = new FakeAuthState { Authenticated = true };
        var update = new FakeUpdatePresenter
        {
            Result = UpdatePromptResult.Completed
        };
        var navigation = new FakeNavigation();
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, update, host).StartAsync();

        Assert.Equal(StartupOutcome.ForcedUpdate, outcome);
        Assert.Equal(1, update.Calls);
        Assert.Equal(0, navigation.Calls);
        Assert.Equal(0, host.MainCalls);
        Assert.Equal(0, auth.InitializeCalls);
    }

    [Fact]
    public async Task VersionFailure_Continues_To_Auth()
    {
        var version = new FakeVersionService
        {
            Result = VersionCheckResult.Failure(
                VersionCheckStatus.Timeout, "1.1", "timeout")
        };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, new FakeNavigation(),
            new FakeUpdatePresenter(), host).StartAsync();

        Assert.Equal(StartupOutcome.Completed, outcome);
        Assert.Equal(1, auth.InitializeCalls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task VersionException_Continues_To_Auth()
    {
        var version = new FakeVersionService
        {
            Exception = new InvalidOperationException("boom")
        };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, new FakeNavigation(),
            new FakeUpdatePresenter(), host).StartAsync();

        Assert.Equal(StartupOutcome.Completed, outcome);
        Assert.Equal(1, auth.InitializeCalls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task AuthInitializationFailure_Does_Not_Enter_Main()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState
        {
            Authenticated = true,
            ExceptionOnInitialize = new InvalidOperationException("auth")
        };
        var navigation = new FakeNavigation
        {
            Result = LoginFlowResult.Cancelled
        };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, new FakeUpdatePresenter(), host)
            .StartAsync();

        Assert.Equal(StartupOutcome.LoginCancelled, outcome);
        Assert.Equal(1, navigation.Calls);
        Assert.Equal(0, host.MainCalls);
    }

    [Fact]
    public async Task TwoConcurrentStarts_Check_Version_Once()
    {
        var version = new FakeVersionService
        {
            Pending = new TaskCompletionSource<VersionCheckResult>(
                TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();
        var coordinator = Create(
            version, auth, new FakeNavigation(),
            new FakeUpdatePresenter(), host);

        var first = coordinator.StartAsync();
        var second = coordinator.StartAsync();

        Assert.Equal(1, version.Calls);
        Assert.Equal(0, auth.InitializeCalls);

        version.Pending.SetResult(NoUpdate);
        var outcomes = await Task.WhenAll(first, second);

        Assert.All(outcomes,
            outcome => Assert.Equal(StartupOutcome.Completed, outcome));
        Assert.Equal(1, auth.InitializeCalls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task TwoConcurrentStarts_Initialize_Auth_Once()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState
        {
            Authenticated = true,
            PendingInitialize = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var host = new FakeHost();
        var coordinator = Create(
            version, auth, new FakeNavigation(),
            new FakeUpdatePresenter(), host);

        var first = coordinator.StartAsync();
        var second = coordinator.StartAsync();

        Assert.Equal(1, version.Calls);
        Assert.Equal(1, auth.InitializeCalls);

        auth.PendingInitialize.SetResult(true);
        var outcomes = await Task.WhenAll(first, second);

        Assert.All(outcomes,
            outcome => Assert.Equal(StartupOutcome.Completed, outcome));
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task TwoConcurrentStarts_Navigate_Login_Once()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = false };
        var navigation = new FakeNavigation
        {
            Pending = new TaskCompletionSource<LoginFlowResult>(
                TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var host = new FakeHost();
        var coordinator = Create(
            version, auth, navigation, new FakeUpdatePresenter(), host);

        var first = coordinator.StartAsync();
        var second = coordinator.StartAsync();

        Assert.Equal(1, navigation.Calls);

        auth.Authenticated = true;
        navigation.Pending.SetResult(LoginFlowResult.Success);
        var outcomes = await Task.WhenAll(first, second);

        Assert.All(outcomes,
            outcome => Assert.Equal(StartupOutcome.Completed, outcome));
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task CompletedStart_Does_Not_Run_Again()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();
        var coordinator = Create(
            version, auth, new FakeNavigation(),
            new FakeUpdatePresenter(), host);

        Assert.Equal(
            StartupOutcome.Completed,
            await coordinator.StartAsync());
        Assert.Equal(
            StartupOutcome.Completed,
            await coordinator.StartAsync());

        Assert.Equal(1, version.Calls);
        Assert.Equal(1, auth.InitializeCalls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task FailedStart_Can_Be_Retried()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost
        {
            ExceptionOnMain = new InvalidOperationException("main")
        };
        var coordinator = Create(
            version, auth, new FakeNavigation(),
            new FakeUpdatePresenter(), host);

        Assert.Equal(
            StartupOutcome.Failed,
            await coordinator.StartAsync());
        Assert.Equal(1, host.MainCalls);

        host.ExceptionOnMain = null;
        Assert.Equal(
            StartupOutcome.Completed,
            await coordinator.StartAsync());

        Assert.Equal(2, version.Calls);
        Assert.Equal(2, host.MainCalls);
    }

    [Fact]
    public async Task CallerCancellation_Does_Not_Cancel_Startup()
    {
        var version = new FakeVersionService
        {
            Pending = new TaskCompletionSource<VersionCheckResult>(
                TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();
        var coordinator = Create(
            version, auth, new FakeNavigation(),
            new FakeUpdatePresenter(), host);

        using var cts = new CancellationTokenSource();
        var waiting = coordinator.StartAsync(cts.Token);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => waiting);

        version.Pending.SetResult(NoUpdate);
        var outcome = await coordinator.StartAsync();

        Assert.Equal(StartupOutcome.Completed, outcome);
        Assert.Equal(1, version.Calls);
        Assert.Equal(1, host.MainCalls);
    }

    [Fact]
    public async Task OptionalUpdate_DisplayFailure_Does_Not_Enter_Main()
    {
        var version = new FakeVersionService { Result = OptionalUpdate };
        var update = new FakeUpdatePresenter
        {
            Exception = new InvalidOperationException("update")
        };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, new FakeNavigation(), update, host)
            .StartAsync();

        Assert.Equal(StartupOutcome.Failed, outcome);
        Assert.Equal(0, host.MainCalls);
        Assert.Equal(0, auth.InitializeCalls);
    }

    [Fact]
    public async Task OptionalUpdate_DisplayResultFailure_Does_Not_Enter_Main()
    {
        var version = new FakeVersionService { Result = OptionalUpdate };
        var update = new FakeUpdatePresenter
        {
            Result = UpdatePromptResult.Failed
        };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, new FakeNavigation(), update, host)
            .StartAsync();

        Assert.Equal(StartupOutcome.Failed, outcome);
        Assert.Equal(0, host.MainCalls);
        Assert.Equal(0, auth.InitializeCalls);
    }

    [Fact]
    public async Task ForcedUpdate_DisplayFailure_Does_Not_Enter_Main()
    {
        var version = new FakeVersionService { Result = ForcedUpdate };
        var update = new FakeUpdatePresenter
        {
            Exception = new InvalidOperationException("update")
        };
        var auth = new FakeAuthState { Authenticated = true };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, new FakeNavigation(), update, host)
            .StartAsync();

        Assert.Equal(StartupOutcome.Failed, outcome);
        Assert.Equal(0, host.MainCalls);
    }

    [Fact]
    public async Task LoginException_Does_Not_Enter_Main()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = false };
        var navigation = new FakeNavigation
        {
            Exception = new InvalidOperationException("login")
        };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, new FakeUpdatePresenter(), host)
            .StartAsync();

        Assert.Equal(StartupOutcome.Failed, outcome);
        Assert.Equal(0, host.MainCalls);
    }

    [Fact]
    public async Task LoginFailed_Does_Not_Enter_Main()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = false };
        var navigation = new FakeNavigation
        {
            Result = LoginFlowResult.Failed
        };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, new FakeUpdatePresenter(), host)
            .StartAsync();

        Assert.Equal(StartupOutcome.Failed, outcome);
        Assert.Equal(0, host.MainCalls);
        Assert.Contains(host.Messages, message =>
            message.Contains("登录失败"));
    }

    [Fact]
    public async Task LoginCancelled_Does_Not_Enter_Main()
    {
        var version = new FakeVersionService { Result = NoUpdate };
        var auth = new FakeAuthState { Authenticated = false };
        var navigation = new FakeNavigation
        {
            Result = LoginFlowResult.Cancelled
        };
        var host = new FakeHost();

        var outcome = await Create(
            version, auth, navigation, new FakeUpdatePresenter(), host)
            .StartAsync();

        Assert.Equal(StartupOutcome.LoginCancelled, outcome);
        Assert.Equal(0, host.MainCalls);
        Assert.Contains(host.Messages, message =>
            message.Contains("登录已取消"));
    }

    private sealed class FakeVersionService : IVersionService
    {
        public int Calls;
        public Exception? Exception;
        public VersionCheckResult Result = NoUpdate;
        public TaskCompletionSource<VersionCheckResult>? Pending;

        public Task<VersionCheckResult> CheckAsync(
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);

            if (Exception is not null)
                throw Exception;

            if (Pending is not null)
                return Pending.Task;

            return Task.FromResult(Result);
        }
    }

    private sealed class FakeAuthState : IAuthStateService
    {
        public bool Authenticated;

        public int InitializeCalls;

        public Exception? ExceptionOnInitialize;
        public TaskCompletionSource<bool>? PendingInitialize;

        public AuthSnapshot Snapshot => Authenticated
            ? new AuthSnapshot(
                AuthStatus.Authenticated, "test-token",
                DateTimeOffset.UtcNow.AddHours(1), 1)
            : new AuthSnapshot(
                AuthStatus.Unauthenticated, null, null, 0);

        public string? Token => Authenticated ? "test-token" : null;

        public bool IsAuthenticated => Authenticated;

        public event AuthChangedHandler? AuthChanged
        {
            add { }
            remove { }
        }

        public event Action<long>? AuthenticationRequired
        {
            add { }
            remove { }
        }

        public Task InitializeAsync(
            CancellationToken cancellationToken = default)
        {
            InitializeCalls++;

            if (ExceptionOnInitialize is not null)
                throw ExceptionOnInitialize;

            if (PendingInitialize is not null)
                return PendingInitialize.Task;

            return Task.CompletedTask;
        }

        public Task SignInAsync(
            string token,
            CancellationToken cancellationToken = default)
        {
            Authenticated = true;
            return Task.CompletedTask;
        }

        public Task SignOutAsync(
            CancellationToken cancellationToken = default)
        {
            Authenticated = false;
            return Task.CompletedTask;
        }

        public Task<AuthInvalidationResult> HandleUnauthorizedAsync(
            long observedEpoch)
            => Task.FromResult(
                new AuthInvalidationResult(false, false, observedEpoch));

        public bool IsAuthenticationRequiredCurrent(
            long invalidationEpoch)
            => false;
    }

    private sealed class FakeNavigation : IAppNavigationCoordinator
    {
        public int Calls;
        public LoginFlowResult Result;
        public Exception? Exception;
        public Func<Task<LoginFlowResult>>? Handler;
        public TaskCompletionSource<LoginFlowResult>? Pending;

        public Task<LoginFlowResult> ShowLoginAsync()
        {
            Calls++;

            if (Exception is not null)
                throw Exception;

            if (Handler is not null)
                return Handler();

            if (Pending is not null)
                return Pending.Task;

            return Task.FromResult(Result);
        }

        public Task<bool> TryCloseStaleLoginAsync()
            => Task.FromResult(true);
    }

    private sealed class FakeUpdatePresenter : IUpdatePagePresenter
    {
        public int Calls;
        public int FailureCount;
        public UpdatePromptResult Result = UpdatePromptResult.Completed;
        public Exception? Exception;

        public Task<UpdatePromptResult> ShowAsync(
            VersionCheckResult result)
        {
            Calls++;

            if (Exception is not null)
                throw Exception;

            if (Result == UpdatePromptResult.Failed)
                FailureCount++;

            return Task.FromResult(Result);
        }
    }

    private sealed class FakeHost : IStartupHost
    {
        public int MainCalls;
        public int MessageCalls;
        public Exception? ExceptionOnMain;
        public List<string> Messages { get; } = new();

        public Task ShowMainAsync()
        {
            MainCalls++;

            if (ExceptionOnMain is not null)
                throw ExceptionOnMain;

            return Task.CompletedTask;
        }

        public Task ShowStartupMessageAsync(string message)
        {
            MessageCalls++;
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
