using FlashConnect.Services.Version;

namespace FlashConnect.Tests;

public class UpdatePagePolicyTests
{
    [Theory]
    [InlineData(UpdateKind.Optional, true)]
    [InlineData(UpdateKind.Forced, false)]
    [InlineData(UpdateKind.None, false)]
    public void Only_Optional_Update_Can_Skip(
        UpdateKind kind, bool expected)
    {
        Assert.Equal(expected, UpdatePagePolicy.CanSkip(kind));
        Assert.Equal(expected, UpdatePagePolicy.CanUseBackButton(kind));
    }

    [Theory]
    [InlineData("https://example.com/download/LCT.apk/", true)]
    [InlineData("http://example.com/app.apk", true)]
    [InlineData("  https://example.com/app.apk  ", true)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData(null, false)]
    [InlineData("not-a-url", false)]
    [InlineData("ftp://example.com/app.apk", false)]
    [InlineData("javascript:alert(1)", false)]
    public void Validates_Http_And_Https_Urls(
        string? url, bool expected)
    {
        Assert.Equal(expected, UpdatePagePolicy.IsValidDownloadUrl(url));
    }
}
