namespace FlashConnect.Services.Auth;

public interface IJwtTokenParser
{
    /// <summary>
    /// 解析 JWT payload 的 exp。仅解析有效期，不验证签名。
    /// </summary>
    bool TryGetExpiry(string? token, out DateTimeOffset expiresAt);
}
