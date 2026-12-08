namespace FlashConnect.Services.Navigation;

public enum LoginSubmissionState
{
    Pending,
    SigningIn,
    Cancelled,
    Completed
}

/// <summary>
/// 登录提交与取消之间的原子边界。
/// 取消只能从 Pending 成功；成功回调只能从 Pending 取得提交权。
/// 取得提交权后，迟到的取消一律忽略。
/// </summary>
public sealed class LoginSubmissionGate
{
    private readonly object _sync = new();
    private LoginSubmissionState _state = LoginSubmissionState.Pending;

    public LoginSubmissionState State
    {
        get
        {
            lock (_sync)
                return _state;
        }
    }

    /// <summary>Pending -> Cancelled；只有第一次取消返回 true。</summary>
    public bool TryCancel()
    {
        lock (_sync)
        {
            if (_state != LoginSubmissionState.Pending)
                return false;

            _state = LoginSubmissionState.Cancelled;
            return true;
        }
    }

    /// <summary>Pending -> SigningIn；取消后或已完成后返回 false。</summary>
    public bool TryBeginSignIn()
    {
        lock (_sync)
        {
            if (_state != LoginSubmissionState.Pending)
                return false;

            _state = LoginSubmissionState.SigningIn;
            return true;
        }
    }

    /// <summary>SigningIn -> Completed；非提交中状态返回 false。</summary>
    public bool TryCompleteSignIn()
    {
        lock (_sync)
        {
            if (_state != LoginSubmissionState.SigningIn)
                return false;

            _state = LoginSubmissionState.Completed;
            return true;
        }
    }

    /// <summary>SigningIn -> Pending；用于认证状态写入失败后允许重试。</summary>
    public bool TryAbortSignIn()
    {
        lock (_sync)
        {
            if (_state != LoginSubmissionState.SigningIn)
                return false;

            _state = LoginSubmissionState.Pending;
            return true;
        }
    }
}
