namespace FlashConnect.Services.Startup;

public enum StartupOutcome
{
    Completed,
    ForcedUpdate,
    LoginCancelled,
    Failed
}

public interface IStartupCoordinator
{
    /// <summary>
    /// 执行进程级启动流程。并发调用共享同一个任务；
    /// 调用方取消只取消等待，不取消已经开始的启动流程。
    /// </summary>
    Task<StartupOutcome> StartAsync(
        CancellationToken cancellationToken = default);
}
