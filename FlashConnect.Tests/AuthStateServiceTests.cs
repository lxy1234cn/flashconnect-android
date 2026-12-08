using System.Text;
using System.Text.Json;
using FlashConnect.Services.Auth;

namespace FlashConnect.Tests;

public class AuthStateServiceTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Initialize_NoToken_IsUnauthenticated()
    {
        var store = new FakeTokenStore();
        var service = CreateService(store, Now);

        await service.InitializeAsync();

        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.Null(service.Token);
        Assert.Equal(1, store.ReadCount);
    }

    [Fact]
    public async Task Initialize_ValidToken_IsAuthenticated()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);

        await service.InitializeAsync();

        Assert.Equal(AuthStatus.Authenticated, service.Snapshot.Status);
        Assert.Equal(token, service.Token);
        Assert.NotNull(service.Snapshot.ExpiresAt);
        Assert.True(service.Snapshot.Epoch > 0);
    }

    [Fact]
    public async Task Initialize_ExpiredToken_ClearsAndIsUnauthenticated()
    {
        var token = CreateToken(Now.AddHours(-1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);

        await service.InitializeAsync();

        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.Null(store.Value);
        Assert.Equal(1, store.ClearCount);
    }

    [Fact]
    public async Task Initialize_MalformedToken_ClearsAndIsUnauthenticated()
    {
        var store = new FakeTokenStore { Value = "not-a-jwt" };
        var service = CreateService(store, Now);

        await service.InitializeAsync();

        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.Null(store.Value);
        Assert.Equal(1, store.ClearCount);
    }

    [Fact]
    public async Task Initialize_ReadFailure_IsUnauthenticated_NoThrow()
    {
        var store = new FakeTokenStore { ThrowOnRead = true };
        var service = CreateService(store, Now);

        await service.InitializeAsync();

        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.Null(service.Token);
    }

    [Fact]
    public async Task Initialize_ConcurrentCalls_ReadOnce()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);

        await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => service.InitializeAsync()));

        Assert.Equal(1, store.ReadCount);
        Assert.Equal(AuthStatus.Authenticated, service.Snapshot.Status);
    }

    [Fact]
    public async Task SignIn_ValidToken_SetsStateAndIncrementsEpoch()
    {
        var store = new FakeTokenStore();
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var before = service.Snapshot.Epoch;
        var token = CreateToken(Now.AddHours(2));

        var changes = 0;
        service.AuthChanged += _ => changes++;

        await service.SignInAsync(token);

        Assert.Equal(AuthStatus.Authenticated, service.Snapshot.Status);
        Assert.Equal(token, store.Value);
        Assert.True(service.Snapshot.Epoch > before);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task SignIn_InvalidToken_ThrowsAndKeepsState()
    {
        var store = new FakeTokenStore();
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SignInAsync("bad-token"));

        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.Null(store.Value);
    }

    [Fact]
    public async Task SignIn_StorageWriteFailure_KeepsMemoryAuth()
    {
        var store = new FakeTokenStore { ThrowOnWrite = true };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var token = CreateToken(Now.AddHours(2));
        await service.SignInAsync(token);

        Assert.Equal(AuthStatus.Authenticated, service.Snapshot.Status);
        Assert.Equal(token, service.Token);
        Assert.Null(store.Value);
    }

    [Fact]
    public async Task SignOut_ClearsToken_DoesNotRaiseAuthenticationRequired()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var authRequired = 0;
        service.AuthenticationRequired += _ => authRequired++;

        await service.SignOutAsync();

        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.Null(store.Value);
        Assert.Equal(0, authRequired);
    }

    [Fact]
    public async Task Unauthorized_SameEpoch_Concurrent_SingleFlight()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var epoch = service.Snapshot.Epoch;
        var clearStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var clearGate = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        store.ClearStarted = clearStarted;
        store.ClearGate = clearGate.Task;

        var authRequired = 0;
        service.AuthenticationRequired += _ => authRequired++;

        var first = service.HandleUnauthorizedAsync(epoch);
        await clearStarted.Task;

        var second = service.HandleUnauthorizedAsync(epoch);
        clearGate.TrySetResult(true);

        var results = await Task.WhenAll(first, second);

        Assert.All(results, r => Assert.True(r.Handled));
        Assert.Equal(1, store.ClearCount);
        Assert.Equal(1, authRequired);
        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
    }

    [Fact]
    public async Task Unauthorized_OldEpoch_IsIgnored_NewTokenSurvives()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var oldEpoch = service.Snapshot.Epoch;
        var newToken = CreateToken(Now.AddHours(2));
        await service.SignInAsync(newToken);

        var result = await service.HandleUnauthorizedAsync(oldEpoch);

        Assert.False(result.Handled);
        Assert.Equal(AuthStatus.Authenticated, service.Snapshot.Status);
        Assert.Equal(newToken, store.Value);
    }

    [Fact]
    public async Task Unauthorized_CleanupFailure_StillInvalidates()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore
        {
            Value = token,
            ThrowOnClear = true
        };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var authRequired = 0;
        service.AuthenticationRequired += _ => authRequired++;

        var result = await service.HandleUnauthorizedAsync(
            service.Snapshot.Epoch);

        Assert.True(result.Handled);
        Assert.True(result.CleanupFailed);
        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.Equal(1, authRequired);
    }

    [Fact]
    public async Task Unauthorized_AfterCompletion_AllowsNewRound()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var authRequired = 0;
        service.AuthenticationRequired += _ => authRequired++;

        await service.HandleUnauthorizedAsync(service.Snapshot.Epoch);
        Assert.Equal(1, authRequired);

        var newToken = CreateToken(Now.AddHours(2));
        await service.SignInAsync(newToken);

        var second = await service.HandleUnauthorizedAsync(
            service.Snapshot.Epoch);

        Assert.True(second.Handled);
        Assert.Equal(2, authRequired);
    }

    [Fact]
    public async Task Unauthorized_ThenSignInDuringCleanup_DoesNotClearNewToken()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var epoch = service.Snapshot.Epoch;
        var clearStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var clearGate = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        store.ClearStarted = clearStarted;
        store.ClearGate = clearGate.Task;

        var authRequired = 0;
        service.AuthenticationRequired += _ => authRequired++;

        var unauthorized = service.HandleUnauthorizedAsync(epoch);
        await clearStarted.Task;

        var newToken = CreateToken(Now.AddHours(2));
        var signIn = service.SignInAsync(newToken);

        clearGate.TrySetResult(true);

        await Task.WhenAll(unauthorized, signIn);

        Assert.Equal(AuthStatus.Authenticated, service.Snapshot.Status);
        Assert.Equal(newToken, store.Value);
        Assert.Equal(0, authRequired);
    }

    [Fact]
    public async Task Epoch_IsStrictlyMonotonic_Across_401_SignIn_SignOut()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var epochs = new List<long> { service.Snapshot.Epoch };

        await service.HandleUnauthorizedAsync(
            service.Snapshot.Epoch);
        epochs.Add(service.Snapshot.Epoch);

        var secondToken = CreateToken(Now.AddHours(2));
        await service.SignInAsync(secondToken);
        epochs.Add(service.Snapshot.Epoch);

        await service.SignOutAsync();
        epochs.Add(service.Snapshot.Epoch);

        for (var i = 1; i < epochs.Count; i++)
            Assert.True(epochs[i] > epochs[i - 1]);

        Assert.Equal(epochs.Count, epochs.Distinct().Count());
    }

    [Fact]
    public async Task AuthenticationRequired_EventEpoch_IsCurrent_WhenNoRelogin()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        long? eventEpoch = null;
        service.AuthenticationRequired += epoch => eventEpoch = epoch;

        await service.HandleUnauthorizedAsync(service.Snapshot.Epoch);

        Assert.NotNull(eventEpoch);
        Assert.True(service.IsAuthenticationRequiredCurrent(eventEpoch!.Value));
    }

#pragma warning disable xUnit1031 // 测试故意在 AuthChanged 中同步完成登录/退出，构造事件前竞态
    [Fact]
    public async Task AuthenticationRequired_Stale_AfterSignInBeforeEvent()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var newToken = CreateToken(Now.AddHours(2));
        var signedIn = false;
        long? eventEpoch = null;

        service.AuthChanged += snapshot =>
        {
            if (!signedIn &&
                snapshot.Status == AuthStatus.Unauthenticated)
            {
                signedIn = true;
                service.SignInAsync(newToken)
                    .GetAwaiter()
                    .GetResult();
            }
        };

        service.AuthenticationRequired += epoch => eventEpoch = epoch;

        await service.HandleUnauthorizedAsync(service.Snapshot.Epoch);

        Assert.True(signedIn);
        Assert.Equal(AuthStatus.Authenticated, service.Snapshot.Status);
        Assert.NotNull(eventEpoch);
        Assert.False(service.IsAuthenticationRequiredCurrent(eventEpoch!.Value));
    }

    [Fact]
    public async Task AuthenticationRequired_Stale_AfterSignOutBeforeEvent()
    {
        var token = CreateToken(Now.AddHours(1));
        var store = new FakeTokenStore { Value = token };
        var service = CreateService(store, Now);
        await service.InitializeAsync();

        var signedOut = false;
        long? eventEpoch = null;

        service.AuthChanged += snapshot =>
        {
            if (!signedOut &&
                snapshot.Status == AuthStatus.Unauthenticated)
            {
                signedOut = true;
                service.SignOutAsync()
                    .GetAwaiter()
                    .GetResult();
            }
        };

        service.AuthenticationRequired += epoch => eventEpoch = epoch;

        await service.HandleUnauthorizedAsync(service.Snapshot.Epoch);

        Assert.True(signedOut);
        Assert.Equal(AuthStatus.Unauthenticated, service.Snapshot.Status);
        Assert.NotNull(eventEpoch);
        Assert.False(service.IsAuthenticationRequiredCurrent(eventEpoch!.Value));
    }
#pragma warning restore xUnit1031

    private static AuthStateService CreateService(
        FakeTokenStore store,
        DateTimeOffset now)
    {
        return new AuthStateService(
            store,
            new JwtTokenParser(),
            new FakeTimeProvider { UtcNow = now });
    }

    private static string CreateToken(DateTimeOffset expiresAt)
    {
        var payload = JsonSerializer.Serialize(new
        {
            exp = expiresAt.ToUnixTimeSeconds(),
            username = "test"
        });

        var base64 = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(payload))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return $"eyJhbGciOiJub25lIn0.{base64}.";
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; }

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private sealed class FakeTokenStore : ITokenStore
    {
        public string? Value { get; set; }
        public int ReadCount { get; private set; }
        public int WriteCount { get; private set; }
        public int ClearCount { get; private set; }
        public bool ThrowOnRead { get; set; }
        public bool ThrowOnWrite { get; set; }
        public bool ThrowOnClear { get; set; }

        public TaskCompletionSource<bool>? ClearStarted { get; set; }
        public Task? ClearGate { get; set; }

        public Task<string?> ReadAsync(
            CancellationToken cancellationToken = default)
        {
            ReadCount++;
            if (ThrowOnRead)
                throw new IOException("read failed");

            return Task.FromResult(Value);
        }

        public Task WriteAsync(
            string token,
            CancellationToken cancellationToken = default)
        {
            WriteCount++;
            if (ThrowOnWrite)
                throw new IOException("write failed");

            Value = token;
            return Task.CompletedTask;
        }

        public async Task ClearAsync(
            CancellationToken cancellationToken = default)
        {
            ClearCount++;
            if (ThrowOnClear)
                throw new IOException("clear failed");

            ClearStarted?.TrySetResult(true);

            if (ClearGate != null)
                await ClearGate;

            Value = null;
        }
    }
}
