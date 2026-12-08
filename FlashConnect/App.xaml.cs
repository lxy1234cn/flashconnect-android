using Microsoft.Maui.ApplicationModel;
using FlashConnect.Services;
using FlashConnect.Services.Startup;
using FlashConnect.Views;

namespace FlashConnect;

public partial class App : Application
{
    public App(IStartupCoordinator startup)
    {
        InitializeComponent();

        // 认证与版本检查完成前只显示启动占位页，不能提前创建主界面。
        var startupPage = new StartupPage();
        var shell = new Shell
        {
            FlyoutBehavior = FlyoutBehavior.Disabled
        };
        shell.Items.Add(new ShellContent
        {
            Content = startupPage,
            Route = "Startup"
        });
        MainPage = shell;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await startup.StartAsync();
            }
            catch (Exception ex)
            {
                FileLogger.Write(
                    "STARTUP", $"启动入口异常: {ex}",
                    LogLevel.Error);
                startupPage.SetStatus("启动失败，请重新打开应用");
            }
        });
    }
}
