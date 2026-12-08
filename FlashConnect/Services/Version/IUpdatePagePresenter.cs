namespace FlashConnect.Services.Version;

public enum UpdatePromptResult
{
    Completed,
    Failed
}

public interface IUpdatePagePresenter
{
    /// <summary>
    /// 展示更新页；已存在同一个更新页时复用，不重复 Push。
    /// 可选更新在用户“暂不更新”后返回 Completed；
    /// 强制更新页面不会正常返回；Push/展示失败返回 Failed。
    /// </summary>
    Task<UpdatePromptResult> ShowAsync(VersionCheckResult result);
}
