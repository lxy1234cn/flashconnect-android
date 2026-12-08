using FlashConnect.Services.Version;

namespace FlashConnect.Tests;

public class SemanticVersionTests
{
    [Fact]
    public void Parses_TwoPart_Version()
    {
        Assert.True(SemanticVersion.TryParse("1.1", out var version));
        Assert.Equal(new SemanticVersion(1, 1, 0, 0), version);
    }

    [Fact]
    public void Parses_FourPart_Version()
    {
        Assert.True(SemanticVersion.TryParse("2.0.1.3", out var version));
        Assert.Equal(new SemanticVersion(2, 0, 1, 3), version);
    }

    [Fact]
    public void Parses_Optional_V_Prefix()
    {
        Assert.True(SemanticVersion.TryParse("v2.0", out var version));
        Assert.Equal(new SemanticVersion(2, 0, 0, 0), version);
    }

    [Theory]
    [InlineData("1.1", "2.0", -1)]
    [InlineData("2.0", "2.0", 0)]
    [InlineData("2.0", "2.0.1", -1)]
    [InlineData("2.1", "2.0", 1)]
    [InlineData("1.1", "1.1.1", -1)]
    public void Compares_Semantically(string left, string right, int expected)
    {
        Assert.True(SemanticVersion.TryParse(left, out var a));
        Assert.True(SemanticVersion.TryParse(right, out var b));
        Assert.Equal(expected, Math.Sign(a.CompareTo(b)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("1")]
    [InlineData("1.1.1.1.1")]
    [InlineData("1.a")]
    [InlineData("1.-1")]
    [InlineData("+1.1")]
    public void Rejects_Invalid_Versions(string text)
    {
        Assert.False(SemanticVersion.TryParse(text, out _));
    }
}
