namespace FlashConnect.Services.Auth;

public sealed class AuthStateService : IAuthStateService
{
    private readonly ITokenStore _tokenStore;
    private readonly IJwtTokenParser _jwtParser;
    private readonly TimeProvider _timeProvider;
    private readonly Action<string, Exception?>? _log;

    private readonly SemaphoreSlim _stateGate = new(1, 1);
    private readonly SemaphoreSlim _storageGate = new(1, 1);
    private readonly object _initLock = new();

    private AuthSnapshot _snapshot =
        new(AuthStatus.Unknown, null, null, 0);

    private Task? _initializeTask;
    private bool _initialized;
    private long _epoch;

    private Task<AuthInvalidationResult>? _invalidationTask;
    private long _invalidationEpoch;

    public AuthStateService(
        ITokenStore tokenStore,
        IJwtTokenParser jwtParser,
        TimeProvider timeProvider,
        Action<string, Exception?>? log = null)
    {
        _tokenStore = tokenStore;
        _jwtParser = jwtParser;
        _timeProvider = timeProvider;
        _log = log;
    }

    public AuthSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public string? Token => Snapshot.Token;

    public bool IsAuthenticated =>
        Snapshot.Status == AuthStatus.Authenticated;

    public event AuthChangedHandler? AuthChanged;

    public event Action<long>? AuthenticationRequired;

    public bool IsAuthenticationRequiredCurrent(long invalidationEpoch)
    {
        var snapshot = Snapshot;
        return snapshot.Status == AuthStatus.Unauthenticated &&
               snapshot.Epoch == invalidationEpoch;
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        lock (_initLock)
        {
            if (_initializeTask == null ||
                _initializeTask.IsFaulted ||
                _initializeTask.IsCanceled)
            {
                _initializeTask = InitializeCoreAsync(cancellationToken);
            }

            return _initializeTask;
        }
    }

    private async Task InitializeCoreAsync(CancellationToken cancellationToken)
    {
        var changed = false;

        try
        {
            await _stateGate.WaitAsync(cancellationToken);
            try
            {
                if (_initialized)
                    return;

                string? token = null;
                var readFailed = false;

                await _storageGate.WaitAsync(cancellationToken);
                try
                {
                    token = await _tokenStore.ReadAsync(cancellationToken);
                }
                catch (Exception ex)
                {
                    readFailed = true;
                    Log("读取 Token 失败", ex);
                }
                finally
                {
                    _storageGate.Release();
                }

                var valid = false;
                DateTimeOffset expiresAt = default;

                if (!readFailed &&
                    !string.IsNullOrWhiteSpace(token) &&
                    _jwtParser.TryGetExpiry(token, out expiresAt) &&
                    expiresAt > _timeProvider.GetUtcNow())
                {
                    valid = true;
                }

                if (!valid &&
                    !readFailed &&
                    !string.IsNullOrWhiteSpace(token))
                {
                    await _storageGate.WaitAsync(cancellationToken);
                    try
                    {
                        await _tokenStore.ClearAsync(cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        Log("清理无效 Token 失败", ex);
                    }
                    finally
                    {
                        _storageGate.Release();
                    }
                }

                _snapshot = new AuthSnapshot(
                    valid ? AuthStatus.Authenticated : AuthStatus.Unauthenticated,
                    valid ? token : null,
                    valid ? expiresAt : null,
                    ++_epoch);

                _initialized = true;
                changed = true;
            }
            finally
            {
                _stateGate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log("初始化认证状态失败", ex);

            await _stateGate.WaitAsync(CancellationToken.None);
            try
            {
                _snapshot = new AuthSnapshot(
                    AuthStatus.Unauthenticated, null, null, ++_epoch);
                _initialized = true;
                changed = true;
            }
            finally
            {
                _stateGate.Release();
            }
        }

        if (changed)
            RaiseAuthChanged();
    }

    public async Task SignInAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new ArgumentException("Token 不能为空", nameof(token));

        if (!_jwtParser.TryGetExpiry(token, out var expiresAt) ||
            expiresAt <= _timeProvider.GetUtcNow())
        {
            throw new InvalidOperationException("Token 无效或已过期");
        }

        await _stateGate.WaitAsync(cancellationToken);
        try
        {
            await _storageGate.WaitAsync(cancellationToken);
            try
            {
                await _tokenStore.WriteAsync(token, cancellationToken);
            }
            catch (Exception ex)
            {
                // 内存仍可登录；下次启动可能需要重新登录。
                Log("保存 Token 失败", ex);
            }
            finally
            {
                _storageGate.Release();
            }

            _snapshot = new AuthSnapshot(
                AuthStatus.Authenticated,
                token,
                expiresAt,
                ++_epoch);

            _initialized = true;
            _invalidationTask = null;
            _invalidationEpoch = 0;
        }
        finally
        {
            _stateGate.Release();
        }

        RaiseAuthChanged();
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        await _stateGate.WaitAsync(cancellationToken);
        try
        {
            _snapshot = new AuthSnapshot(
                AuthStatus.SigningOut, null, null, ++_epoch);
            _initialized = true;
            _invalidationTask = null;
            _invalidationEpoch = 0;

            await _storageGate.WaitAsync(cancellationToken);
            try
            {
                await _tokenStore.ClearAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                Log("退出登录时清理 Token 失败", ex);
            }
            finally
            {
                _storageGate.Release();
            }

            _snapshot = new AuthSnapshot(
                AuthStatus.Unauthenticated, null, null, _snapshot.Epoch);
        }
        finally
        {
            _stateGate.Release();
        }

        RaiseAuthChanged();
    }

    public async Task<AuthInvalidationResult> HandleUnauthorizedAsync(
        long observedEpoch)
    {
        Task<AuthInvalidationResult>? existingTask = null;
        TaskCompletionSource<AuthInvalidationResult>? tcs = null;
        string? oldToken = null;
        var owner = false;
        var invalidationEpoch = observedEpoch + 1;

        await _stateGate.WaitAsync();
        try
        {
            if (_invalidationTask != null &&
                _invalidationEpoch == observedEpoch)
            {
                existingTask = _invalidationTask;
            }
            else if (observedEpoch != _snapshot.Epoch)
            {
                return AuthInvalidationResult.Stale(observedEpoch);
            }
            else if (_snapshot.Status is
                     AuthStatus.Unauthenticated or AuthStatus.SigningOut)
            {
                return AuthInvalidationResult.Ignored(observedEpoch);
            }
            else
            {
                owner = true;
                oldToken = _snapshot.Token;

                _invalidationEpoch = observedEpoch;
                tcs = new TaskCompletionSource<AuthInvalidationResult>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                _invalidationTask = tcs.Task;

                // snapshot 与内部计数器必须同步推进，避免后续 SignIn/SignOut 复用 Epoch。
                _epoch = invalidationEpoch;
                _snapshot = new AuthSnapshot(
                    AuthStatus.SigningOut,
                    null,
                    null,
                    invalidationEpoch);

                _initialized = true;
            }
        }
        finally
        {
            _stateGate.Release();
        }

        if (!owner)
            return await existingTask!;

        var cleanupFailed = false;
        var shouldNotify = false;

        try
        {
            await _storageGate.WaitAsync();
            try
            {
                string? storedToken = null;

                try
                {
                    storedToken = await _tokenStore.ReadAsync();
                }
                catch (Exception ex)
                {
                    cleanupFailed = true;
                    Log("401 清理时读取 Token 失败", ex);
                }

                if (!cleanupFailed &&
                    string.Equals(storedToken, oldToken, StringComparison.Ordinal))
                {
                    try
                    {
                        await _tokenStore.ClearAsync()
                            .WaitAsync(TimeSpan.FromSeconds(2));
                    }
                    catch (Exception ex)
                    {
                        cleanupFailed = true;
                        Log("401 清理 SecureStorage 失败", ex);
                    }
                }
            }
            finally
            {
                _storageGate.Release();
            }

            await _stateGate.WaitAsync();
            try
            {
                if (ReferenceEquals(_invalidationTask, tcs!.Task) &&
                    _invalidationEpoch == observedEpoch)
                {
                    if (_snapshot.Epoch == observedEpoch + 1 &&
                        _snapshot.Status == AuthStatus.SigningOut)
                    {
                        _snapshot = new AuthSnapshot(
                            AuthStatus.Unauthenticated,
                            null,
                            null,
                            _snapshot.Epoch);
                        shouldNotify = true;
                    }

                    _invalidationTask = null;
                    _invalidationEpoch = 0;
                }
            }
            finally
            {
                _stateGate.Release();
            }
        }
        catch (Exception ex)
        {
            cleanupFailed = true;
            Log("401 失效处理异常", ex);

            await _stateGate.WaitAsync();
            try
            {
                if (ReferenceEquals(_invalidationTask, tcs!.Task) &&
                    _invalidationEpoch == observedEpoch)
                {
                    if (_snapshot.Epoch == observedEpoch + 1 &&
                        _snapshot.Status == AuthStatus.SigningOut)
                    {
                        _snapshot = new AuthSnapshot(
                            AuthStatus.Unauthenticated,
                            null,
                            null,
                            _snapshot.Epoch);
                        shouldNotify = true;
                    }

                    _invalidationTask = null;
                    _invalidationEpoch = 0;
                }
            }
            finally
            {
                _stateGate.Release();
            }
        }

        var result = new AuthInvalidationResult(
            Handled: true,
            CleanupFailed: cleanupFailed,
            Epoch: observedEpoch);

        try
        {
            if (shouldNotify)
            {
                RaiseAuthChanged();
                RaiseAuthenticationRequired(invalidationEpoch);
            }
        }
        finally
        {
            tcs.TrySetResult(result);
        }

        return result;
    }

    private void RaiseAuthChanged()
    {
        var handlers = AuthChanged;
        if (handlers == null)
            return;

        var snapshot = Snapshot;

        foreach (AuthChangedHandler handler in handlers.GetInvocationList())
        {
            try
            {
                handler(snapshot);
            }
            catch (Exception ex)
            {
                Log("AuthChanged 订阅者异常", ex);
            }
        }
    }

    private void RaiseAuthenticationRequired(long invalidationEpoch)
    {
        var handlers = AuthenticationRequired;
        if (handlers == null)
            return;

        foreach (Action<long> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(invalidationEpoch);
            }
            catch (Exception ex)
            {
                Log("AuthenticationRequired 订阅者异常", ex);
            }
        }
    }

    private void Log(string message, Exception? exception)
        => _log?.Invoke(message, exception);
}
