namespace FlashConnect.Services.Navigation;

public enum LoginFlowResult
{
    Success,
    Cancelled,
    Failed
}

public delegate void LoginCompletedHandler(LoginFlowResult result);
