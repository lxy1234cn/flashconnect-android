using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using FlashConnect.Views;

namespace FlashConnect.Services.Startup;

public sealed class MauiStartupHost : IStartupHost
{
    public Task ShowMainAsync()
        => MainThread.InvokeOnMainThreadAsync(() =>
        {
            var app = Application.Current;
            if (app is null)
                return;

            // 防止并发或异常重试时创建第二个主 Shell。
            if (app.MainPage is AppShell)
                return;

            app.MainPage = new AppShell();
        });

    public Task ShowStartupMessageAsync(string message)
        => MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (Shell.Current?.CurrentPage is StartupPage page)
                page.SetStatus(message);
        });
}
