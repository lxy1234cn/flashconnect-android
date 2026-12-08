using Android.OS;
using Android.Views;
using FlashConnect.Services;
using FlashConnect.Services.Auth;
using FlashConnect.Services.Navigation;

namespace FlashConnect.Views;

public partial class LoginPage : ContentPage
{
    private readonly ApiClient _api;
    private readonly IAuthStateService _auth;
    private readonly LoginSubmissionGate _gate = new();
    private bool _isForgotMode;
    private int _loginCompletedRaised;

    public event LoginCompletedHandler? LoginCompleted;

    public LoginPage(ApiClient api, IAuthStateService auth)
    {
        InitializeComponent();
        _api = api;
        _auth = auth;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();

        // 登录页白底 → 白色状态栏 + 深色图标
#if ANDROID
        if (Platform.CurrentActivity?.Window != null && Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
        {
            var win = Platform.CurrentActivity.Window;
            win.ClearFlags(WindowManagerFlags.TranslucentStatus);
            win.AddFlags(WindowManagerFlags.DrawsSystemBarBackgrounds);
            win.SetStatusBarColor(Android.Graphics.Color.ParseColor("#FF5252"));
            win.DecorView.SystemUiVisibility = (StatusBarVisibility)(
                SystemUiFlags.LayoutStable);
        }
#endif
    }

    // ===== UI 切换 =====

    private void ShowLoginMode()
    {
        _isForgotMode = false;
        SubtitleLabel.Text = "欢迎回来";
        ForgotFields.IsVisible = false;
        LoginBtn.IsVisible = true;
        RegisterBtn.IsVisible = true;
        ResetBtn.IsVisible = false;
        ForgotPassLabel.IsVisible = true;
        BackToLoginLabel.IsVisible = false;
        InfoLabel.IsVisible = false;
    }

    private void ShowForgotMode()
    {
        _isForgotMode = true;
        SubtitleLabel.Text = "找回密码";
        ForgotFields.IsVisible = true;
        LoginBtn.IsVisible = false;
        RegisterBtn.IsVisible = false;
        ResetBtn.IsVisible = true;
        ForgotPassLabel.IsVisible = false;
        BackToLoginLabel.IsVisible = true;
        InfoLabel.IsVisible = false;
        SendCodeBtn.IsEnabled = true;
        SendCodeBtn.Text = "发送";
    }

    // ===== 登录 =====

    private async void OnLoginClicked(object? sender, EventArgs e)
    {
        var username = UsernameEntry.Text?.Trim();
        var password = PasswordEntry.Text;

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ShowInfo("请输入用户名和密码", true);
            return;
        }

        LoginBtn.IsEnabled = false;
        LoginBtn.Text = "登录中...";
        InfoLabel.IsVisible = false;

        try
        {
            var result = await _api.LoginAsync(username, password);
            if (result?.Code == 200 && result.Data != null)
            {
                await CompleteSignInAsync(result.Data);
            }
            else if (_gate.State == LoginSubmissionState.Pending)
            {
                ShowInfo(result?.Msg ?? "用户名或密码错误", true);
            }
        }
        catch
        {
            if (_gate.State == LoginSubmissionState.Pending)
                ShowInfo("网络错误，请检查连接", true);
        }
        finally
        {
            if (_gate.State == LoginSubmissionState.Pending)
            {
                LoginBtn.IsEnabled = true;
                LoginBtn.Text = "登录";
            }
        }
    }

    // ===== 注册 =====

    private async void OnRegisterClicked(object? sender, EventArgs e)
    {
        var username = UsernameEntry.Text?.Trim();
        var password = PasswordEntry.Text;

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ShowInfo("请输入用户名和密码", true);
            return;
        }

        if (password.Length < 6)
        {
            ShowInfo("密码长度不能少于6位", true);
            return;
        }

        RegisterBtn.IsEnabled = false;
        RegisterBtn.Text = "注册中...";
        InfoLabel.IsVisible = false;

        try
        {
            var result = await _api.RegisterAsync(username, password);
            if (result?.Code == 200 && result.Data != null)
            {
                await CompleteSignInAsync(result.Data);
            }
            else if (_gate.State == LoginSubmissionState.Pending)
            {
                ShowInfo(result?.Msg ?? "注册失败", true);
            }
        }
        catch
        {
            if (_gate.State == LoginSubmissionState.Pending)
                ShowInfo("网络错误，请检查连接", true);
        }
        finally
        {
            if (_gate.State == LoginSubmissionState.Pending)
            {
                RegisterBtn.IsEnabled = true;
                RegisterBtn.Text = "注册";
            }
        }
    }

    // ===== 找回密码 =====

    private void OnForgotPassTapped(object? sender, TappedEventArgs e)
    {
        ShowForgotMode();
    }

    private void OnBackToLoginTapped(object? sender, TappedEventArgs e)
    {
        ShowLoginMode();
    }

    private async void OnSendCodeClicked(object? sender, EventArgs e)
    {
        var email = EmailEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            ShowInfo("请输入邮箱", true);
            return;
        }

        SendCodeBtn.IsEnabled = false;
        SendCodeBtn.Text = "发送中...";

        try
        {
            var result = await _api.ForgotPasswordAsync(email);
            if (result?.Code == 200)
            {
                ShowInfo("验证码已发送到邮箱", false);
                SendCodeBtn.Text = "已发送";
            }
            else
            {
                ShowInfo(result?.Msg ?? "发送失败", true);
                SendCodeBtn.IsEnabled = true;
                SendCodeBtn.Text = "发送";
            }
        }
        catch
        {
            ShowInfo("网络错误，请检查连接", true);
            SendCodeBtn.IsEnabled = true;
            SendCodeBtn.Text = "发送";
        }
    }

    private async void OnResetClicked(object? sender, EventArgs e)
    {
        var email = EmailEntry.Text?.Trim();
        var code = CodeEntry.Text?.Trim();
        var newPassword = NewPassEntry.Text;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(newPassword))
        {
            ShowInfo("请填写完整信息", true);
            return;
        }

        if (newPassword.Length < 6)
        {
            ShowInfo("密码长度不能少于6位", true);
            return;
        }

        ResetBtn.IsEnabled = false;
        ResetBtn.Text = "重置中...";

        try
        {
            var result = await _api.ResetPasswordAsync(email, code, newPassword);
            if (result?.Code == 200)
            {
                ShowInfo("密码已重置，请重新登录", false);
                await Task.Delay(1500);
                ShowLoginMode();
                EmailEntry.Text = "";
                CodeEntry.Text = "";
                NewPassEntry.Text = "";
            }
            else
            {
                ShowInfo(result?.Msg ?? "重置失败", true);
            }
        }
        catch
        {
            ShowInfo("网络错误，请检查连接", true);
        }
        finally
        {
            ResetBtn.IsEnabled = true;
            ResetBtn.Text = "重置密码";
        }
    }

    // ===== 完成 =====

    private async Task CompleteSignInAsync(string token)
    {
        // 取消已先成功：迟到的登录响应直接丢弃，不写入 Token。
        if (!_gate.TryBeginSignIn())
            return;

        CancelLabel.IsEnabled = false;

        try
        {
            // 必须先完成认证状态更新，再报告 Success。
            await _auth.SignInAsync(token);

            if (_gate.TryCompleteSignIn())
                RaiseLoginCompleted(LoginFlowResult.Success);
        }
        catch (Exception ex)
        {
            // 认证状态写入失败：回到 Pending，允许用户重试。
            if (_gate.TryAbortSignIn())
            {
                CancelLabel.IsEnabled = true;
                ShowInfo("登录状态保存失败，请重试", true);
            }

            FileLogger.Write("AUTH", $"登录状态更新失败: {ex}", LogLevel.Error);
        }
    }

    private void OnCancelTapped(object? sender, TappedEventArgs e)
    {
        if (!_gate.TryCancel())
            return;

        DisableActions();
        RaiseLoginCompleted(LoginFlowResult.Cancelled);
    }

    protected override bool OnBackButtonPressed()
    {
        // 已取得认证提交权时忽略返回，避免 Cancelled 与 Token 同时产生。
        if (_gate.TryCancel())
        {
            DisableActions();
            RaiseLoginCompleted(LoginFlowResult.Cancelled);
        }

        return true;
    }

    private void DisableActions()
    {
        CancelLabel.IsEnabled = false;
        LoginBtn.IsEnabled = false;
        RegisterBtn.IsEnabled = false;
    }

    private void RaiseLoginCompleted(LoginFlowResult result)
    {
        if (Interlocked.Exchange(ref _loginCompletedRaised, 1) == 0)
            LoginCompleted?.Invoke(result);
    }

    // ===== 工具 =====

    private void ShowInfo(string msg, bool isError)
    {
        InfoLabel.Text = msg;
        InfoLabel.TextColor = isError ? Color.FromArgb("#E53935") : Color.FromArgb("#43A047");
        InfoLabel.IsVisible = true;
    }
}
