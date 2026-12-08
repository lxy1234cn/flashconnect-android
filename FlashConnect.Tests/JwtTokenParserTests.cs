using System.Text;
using System.Text.Json;
using FlashConnect.Services.Auth;

namespace FlashConnect.Tests;

public class JwtTokenParserTests
{
    [Fact]
    public void Reads_Valid_Expiry()
    {
        var exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
        var token = CreateToken(new { exp });

        var parser = new JwtTokenParser();

        Assert.True(parser.TryGetExpiry(token, out var expiresAt));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(exp), expiresAt);
    }

    [Fact]
    public void Reads_Expired_Expiry()
    {
        var exp = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeSeconds();
        var token = CreateToken(new { exp });

        var parser = new JwtTokenParser();

        Assert.True(parser.TryGetExpiry(token, out var expiresAt));
        Assert.True(expiresAt < DateTimeOffset.UtcNow);
    }

    [Fact]
    public void Rejects_Missing_Exp()
    {
        var token = CreateToken(new { sub = "user" });
        Assert.False(new JwtTokenParser().TryGetExpiry(token, out _));
    }

    [Fact]
    public void Rejects_NonNumeric_Exp()
    {
        var token = CreateToken(new { exp = "not-a-number" });
        Assert.False(new JwtTokenParser().TryGetExpiry(token, out _));
    }

    [Fact]
    public void Rejects_Malformed_Token()
    {
        Assert.False(new JwtTokenParser().TryGetExpiry(null, out _));
        Assert.False(new JwtTokenParser().TryGetExpiry("", out _));
        Assert.False(new JwtTokenParser().TryGetExpiry("only.two", out _));
        Assert.False(new JwtTokenParser().TryGetExpiry("a.b.c.d", out _));
        Assert.False(new JwtTokenParser().TryGetExpiry("a.%%%.c", out _));
    }

    [Fact]
    public void Rejects_Invalid_Json()
    {
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("not-json"))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        Assert.False(new JwtTokenParser().TryGetExpiry($"header.{payload}.sig", out _));
    }

    private static string CreateToken(object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return $"eyJhbGciOiJub25lIn0.{base64}.";
    }
}
