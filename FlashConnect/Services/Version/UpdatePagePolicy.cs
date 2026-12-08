namespace FlashConnect.Services.Version;

/// <summary>更新页的可跳过与下载地址规则；保持纯逻辑，供页面和测试共用。</summary>
public static class UpdatePagePolicy
{
    public static bool CanSkip(UpdateKind kind)
        => kind == UpdateKind.Optional;

    public static bool CanUseBackButton(UpdateKind kind)
        => kind == UpdateKind.Optional;

    public static bool IsValidDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            return false;

        return uri.Scheme == Uri.UriSchemeHttp ||
               uri.Scheme == Uri.UriSchemeHttps;
    }
}
