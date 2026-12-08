using Microsoft.Maui.ApplicationModel;
using FlashConnect.Services;
using FlashConnect.Services.Version;

namespace FlashConnect.Views;

public partial class UpdatePage : ContentPage
{
    private readonly VersionCheckResult _result;
    private readonly TaskCompletionSource<bool> _closed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Completion => _closed.Task;

    public UpdatePage(VersionCheckResult result)
    {
        InitializeComponent();
        _result = result;

        var forced = result.UpdateKind == UpdateKind.Forced;

        TitleLabel.Text = forced ? "需要更新" : "发现新版本";
        CurrentLabel.Text = $"当前版本：{result.CurrentVersion}";
        LatestLabel.Text = $"最新版本：{result.LatestVersion}";
        NotesLabel.Text = string.IsNullOrWhiteSpace(result.UpdateNotes)
            ? "暂无更新说明"
            : result.UpdateNotes;

        SkipBtn.IsVisible = UpdatePagePolicy.CanSkip(result.UpdateKind);

        if (forced &&
            !UpdatePagePolicy.IsValidDownloadUrl(result.DownloadUrl))
        {
            ShowInfo("下载地址无效，请稍后重试", true);
        }

        FileLogger.Write(
            "VERSION",
            $"更新页面展示: {result.UpdateKind} " +
            $"{result.CurrentVersion} -> {result.LatestVersion}");
    }

    private async void OnUpdateClicked(object? sender, EventArgs e)
    {
        var url = _result.DownloadUrl.Trim();

        if (!UpdatePagePolicy.IsValidDownloadUrl(url))
        {
            ShowInfo("下载地址无效，请稍后重试", true);
            FileLogger.Write(
                "VERSION", "浏览器未打开: 下载地址无效",
                LogLevel.Warn);
            return;
        }

        try
        {
            var opened = await Browser.Default.OpenAsync(
                url, BrowserLaunchMode.SystemPreferred);

            if (opened)
            {
                ShowInfo("已打开浏览器，请完成下载并安装", false);
                FileLogger.Write("VERSION", "浏览器打开成功");
            }
            else
            {
                ShowInfo("无法打开系统浏览器，请检查浏览器设置", true);
                FileLogger.Write(
                    "VERSION", "浏览器打开失败: OpenAsync 返回 false",
                    LogLevel.Warn);
            }
        }
        catch (Exception ex)
        {
            ShowInfo("无法打开系统浏览器，请稍后重试", true);
            FileLogger.Write(
                "VERSION", $"浏览器打开异常: {ex}",
                LogLevel.Error);
        }
    }

    private async void OnSkipClicked(object? sender, EventArgs e)
    {
        if (!UpdatePagePolicy.CanSkip(_result.UpdateKind))
            return;

        await CloseAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        if (!UpdatePagePolicy.CanUseBackButton(_result.UpdateKind))
            return true;

        _ = CloseAsync();
        return true;
    }

    private async Task CloseAsync()
    {
        try
        {
            await Navigation.PopModalAsync();
            _closed.TrySetResult(true);
        }
        catch (Exception ex)
        {
            FileLogger.Write(
                "VERSION", $"关闭更新页失败: {ex}",
                LogLevel.Error);
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        try
        {
            if (Shell.Current?.Navigation.ModalStack.Contains(this) == true)
                return;
        }
        catch
        {
            // 导航环境不可用时按已关闭处理，避免调用方永久等待。
        }

        _closed.TrySetResult(true);
    }

    private void ShowInfo(string message, bool error)
    {
        InfoLabel.Text = message;
        InfoLabel.TextColor = error
            ? Color.FromArgb("#E53935")
            : Color.FromArgb("#43A047");
        InfoLabel.IsVisible = true;
    }
}
