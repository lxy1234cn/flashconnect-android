using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using FlashConnect.Views;

namespace FlashConnect.Services.Version;

public sealed class UpdatePagePresenter : IUpdatePagePresenter
{
    private readonly object _lock = new();

    private Task<UpdatePromptResult>? _currentTask;
    private object? _currentToken;

    public Task<UpdatePromptResult> ShowAsync(VersionCheckResult result)
    {
        if (!result.IsUpdateAvailable)
            return Task.FromResult(UpdatePromptResult.Completed);

        lock (_lock)
        {
            if (_currentTask is { IsCompleted: false })
                return _currentTask;

            var token = new object();
            _currentToken = token;
            var task = ShowCoreAsync(result, token);
            _currentTask = task;
            return task;
        }
    }

    private async Task<UpdatePromptResult> ShowCoreAsync(
        VersionCheckResult result,
        object token)
    {
        UpdatePage? page = null;

        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                page = new UpdatePage(result);
                await Shell.Current.Navigation.PushModalAsync(page);
            });

            await page!.Completion;
            return UpdatePromptResult.Completed;
        }
        catch (Exception ex)
        {
            FileLogger.Write(
                "VERSION", $"显示更新页失败: {ex}",
                LogLevel.Error);
            return UpdatePromptResult.Failed;
        }
        finally
        {
            lock (_lock)
            {
                if (ReferenceEquals(_currentToken, token))
                {
                    _currentToken = null;
                    _currentTask = null;
                }
            }
        }
    }
}
