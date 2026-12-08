using FlashConnect.Models;
using FlashConnect.Services.Version;

namespace FlashConnect.Tests;

public class VersionCheckEvaluatorTests
{
    private static SemanticVersion Version(string text)
    {
        Assert.True(SemanticVersion.TryParse(text, out var version));
        return version;
    }

    private static AppVersionResponse Data(
        string version,
        bool forceUpdate = false,
        string downloadUrl = "https://example.com/app.apk")
        => new()
        {
            Version = version,
            ForceUpdate = forceUpdate,
            DownloadUrl = downloadUrl
        };

    private static VersionCheckResult Evaluate(
        string currentText,
        string latestText,
        bool forceUpdate = false,
        string downloadUrl = "https://example.com/app.apk")
        => VersionCheckEvaluator.Evaluate(
            currentText,
            Version(currentText),
            Data(latestText, forceUpdate, downloadUrl));

    [Theory]
    [InlineData("1.1", "1.1", UpdateKind.None)]
    [InlineData("1.1", "1.1.0", UpdateKind.None)]
    [InlineData("1.1", "1.2", UpdateKind.Optional)]
    [InlineData("2.0", "2.0.1", UpdateKind.Optional)]
    [InlineData("1.2", "1.1", UpdateKind.None)]
    public void Evaluates_Version_Relation(
        string current, string latest, UpdateKind expected)
    {
        var result = Evaluate(current, latest);

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(expected, result.UpdateKind);
        Assert.Equal(current, result.CurrentVersion);
        Assert.Equal(latest, result.LatestVersion);
        Assert.Equal(
            expected != UpdateKind.None,
            result.IsUpdateAvailable);
    }

    [Theory]
    [InlineData("1.1", "1.2", true, UpdateKind.Forced)]
    [InlineData("1.1", "1.2", false, UpdateKind.Optional)]
    [InlineData("1.1", "1.1", true, UpdateKind.None)]
    [InlineData("1.2", "1.1", true, UpdateKind.None)]
    public void ForceUpdate_Only_Applies_When_Server_Is_Newer(
        string current, string latest, bool forceUpdate,
        UpdateKind expected)
    {
        var result = Evaluate(
            current, latest, forceUpdate);

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(expected, result.UpdateKind);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("1")]
    [InlineData("1.a")]
    [InlineData("1.1.1.1.1")]
    [InlineData("+1.1")]
    public void Invalid_Server_Version_Is_InvalidResponse(string latest)
    {
        var result = Evaluate("1.1", latest);

        Assert.Equal(VersionCheckStatus.InvalidResponse, result.Status);
        Assert.False(result.IsUpdateAvailable);
    }

    [Fact]
    public void Null_Server_Data_Is_InvalidResponse()
    {
        var result = VersionCheckEvaluator.Evaluate(
            "1.1", Version("1.1"), null);

        Assert.Equal(VersionCheckStatus.InvalidResponse, result.Status);
        Assert.Contains("为空", result.ErrorMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com/app.apk")]
    [InlineData("javascript:alert(1)")]
    public void Update_Requires_Http_Or_Https_Download_Url(string url)
    {
        var result = Evaluate(
            "1.1", "1.2", downloadUrl: url);

        Assert.Equal(VersionCheckStatus.InvalidResponse, result.Status);
        Assert.Contains("下载地址", result.ErrorMessage);
    }

    [Theory]
    [InlineData("https://example.com/app.apk")]
    [InlineData("http://example.com/app.apk")]
    [InlineData("  https://example.com/app.apk  ")]
    public void Accepts_Http_And_Https_Update_Url(string url)
    {
        var result = Evaluate(
            "1.1", "1.2", downloadUrl: url);

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(url.Trim(), result.DownloadUrl);
    }

    [Fact]
    public void Forced_Update_With_Invalid_Url_Remains_Forced()
    {
        var result = Evaluate(
            "1.1", "1.2", forceUpdate: true, downloadUrl: "");

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(UpdateKind.Forced, result.UpdateKind);
        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("", result.DownloadUrl);
    }

    [Fact]
    public void No_Update_Does_Not_Require_Download_Url()
    {
        var result = Evaluate(
            "1.1", "1.1", downloadUrl: "");

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(UpdateKind.None, result.UpdateKind);
    }

    [Fact]
    public void Update_Notes_Is_Empty_Because_Server_Has_No_Field()
    {
        var result = Evaluate("1.1", "1.2");

        Assert.Equal("", result.UpdateNotes);
    }
}
