using FlashConnect.Services.Navigation;

namespace FlashConnect.Tests;

public class LoginSubmissionGateTests
{
    [Fact]
    public async Task Cancel_Before_Late_Success_Discards_Token_Write()
    {
        var gate = new LoginSubmissionGate();
        var response = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var signInStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var signInCalls = 0;

        var lateHandler = Task.Run(async () =>
        {
            var token = await response.Task;

            if (!gate.TryBeginSignIn())
                return;

            Interlocked.Increment(ref signInCalls);
            signInStarted.TrySetResult(true);
            gate.TryCompleteSignIn();
        });

        // 取消先成功。
        Assert.True(gate.TryCancel());

        // 登录请求此时才返回成功。
        response.SetResult("late-token");
        await lateHandler;

        Assert.Equal(0, signInCalls);
        Assert.False(signInStarted.Task.IsCompleted);
        Assert.Equal(LoginSubmissionState.Cancelled, gate.State);
    }

    [Fact]
    public void Success_Claim_First_Then_Cancel_Is_Ignored()
    {
        var gate = new LoginSubmissionGate();

        Assert.True(gate.TryBeginSignIn());
        Assert.False(gate.TryCancel());
        Assert.Equal(LoginSubmissionState.SigningIn, gate.State);

        Assert.True(gate.TryCompleteSignIn());
        Assert.False(gate.TryCancel());
        Assert.Equal(LoginSubmissionState.Completed, gate.State);
    }

    [Fact]
    public void Repeated_Cancel_Completes_Once()
    {
        var gate = new LoginSubmissionGate();
        var completions = 0;

        if (gate.TryCancel())
            completions++;

        if (gate.TryCancel())
            completions++;

        Assert.Equal(1, completions);
        Assert.Equal(LoginSubmissionState.Cancelled, gate.State);
    }

    [Fact]
    public void Failed_SignIn_Can_Be_Retried()
    {
        var gate = new LoginSubmissionGate();

        Assert.True(gate.TryBeginSignIn());
        Assert.True(gate.TryAbortSignIn());
        Assert.Equal(LoginSubmissionState.Pending, gate.State);
        Assert.True(gate.TryBeginSignIn());
    }

    [Fact]
    public async Task Failed_Login_Request_Does_Not_Consume_Submission()
    {
        var gate = new LoginSubmissionGate();
        var request = Task.FromException<string>(
            new HttpRequestException("network"));

        await Assert.ThrowsAsync<HttpRequestException>(() => request);

        Assert.Equal(LoginSubmissionState.Pending, gate.State);
        Assert.True(gate.TryBeginSignIn());
    }

    [Fact]
    public void Normal_Success_Reaches_Completed_And_Cannot_Cancel_Afterwards()
    {
        var gate = new LoginSubmissionGate();

        Assert.Equal(LoginSubmissionState.Pending, gate.State);
        Assert.True(gate.TryBeginSignIn());
        Assert.Equal(LoginSubmissionState.SigningIn, gate.State);
        Assert.True(gate.TryCompleteSignIn());
        Assert.Equal(LoginSubmissionState.Completed, gate.State);
        Assert.False(gate.TryCancel());
        Assert.Equal(LoginSubmissionState.Completed, gate.State);
    }

    [Fact]
    public async Task Concurrent_Cancel_And_SignIn_Claim_Have_Exactly_One_Winner()
    {
        for (var i = 0; i < 200; i++)
        {
            var gate = new LoginSubmissionGate();
            using var start = new ManualResetEventSlim(false);

            var cancelTask = Task.Run(() =>
            {
                start.Wait();
                return gate.TryCancel();
            });

            var signInTask = Task.Run(() =>
            {
                start.Wait();
                return gate.TryBeginSignIn();
            });

            start.Set();
            var results = await Task.WhenAll(cancelTask, signInTask);

            Assert.True(results[0] ^ results[1]);
            Assert.Equal(
                results[0]
                    ? LoginSubmissionState.Cancelled
                    : LoginSubmissionState.SigningIn,
                gate.State);
        }
    }
}
