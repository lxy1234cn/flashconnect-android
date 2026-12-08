namespace FlashConnect.Services.Startup;

/// <summary>启动流程需要的根页面操作；生产实现使用 MAUI Application/Shell。</summary>
public interface IStartupHost
{
    Task ShowMainAsync();

    Task ShowStartupMessageAsync(string message);
}
