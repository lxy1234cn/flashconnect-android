namespace FlashConnect.Services.Navigation;

public interface IAppNavigationCoordinator
{
    /// <summary>
    /// 打开或复用唯一的登录流程；返回 Success / Cancelled / Failed。
    /// </summary>
    Task<LoginFlowResult> ShowLoginAsync();

    /// <summary>
    /// 尝试关闭未处在顶部的残留登录页；无法关闭时返回 false。
    /// </summary>
    Task<bool> TryCloseStaleLoginAsync();
}
