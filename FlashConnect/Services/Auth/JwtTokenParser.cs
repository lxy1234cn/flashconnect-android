using System.Text.Json;

namespace FlashConnect.Services.Auth;

public sealed class JwtTokenParser : IJwtTokenParser
{
    public bool TryGetExpiry(string? token, out DateTimeOffset expiresAt)
    {
        expiresAt = default;

        if (string.IsNullOrWhiteSpace(token))
            return false;

        var parts = token.Split('.');
        if (parts.Length != 3 || string.IsNullOrEmpty(parts[1]))
            return false;

        try
        {
            var payload = DecodeBase64Url(parts[1]);

            using var document = JsonDocument.Parse(payload);
            if (!document.RootElement.TryGetProperty("exp", out var exp) ||
                !exp.TryGetInt64(out var seconds) ||
                seconds <= 0)
            {
                return false;
            }

            expiresAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static byte[] DecodeBase64Url(string value)
    {
        var normalized = value
            .Replace('-', '+')
            .Replace('_', '/');

        normalized = (normalized.Length % 4) switch
        {
            2 => normalized + "==",
            3 => normalized + "=",
            _ => normalized
        };

        return Convert.FromBase64String(normalized);
    }
}
