namespace Zonit.Extensions.Website;

/// <summary>
/// Absolute URLs for files a page points at (share images, the logo), by the rule assets follow.
/// </summary>
internal static class SeoUrls
{
    /// <summary>
    /// <paramref name="value"/> as an absolute URL: an absolute or protocol-relative URL is kept, a path with a leading
    /// slash is joined to <paramref name="origin"/> (host-absolute, as the author wrote it), and a relative path is
    /// rooted at the Site's mount.
    /// </summary>
    /// <remarks>
    /// The same rule as <c>AssetBaseResolver.Root</c>. Before 11.0 a relative path was joined to the origin alone, so
    /// <c>img/share.png</c> on a Site mounted at <c>/docs</c> became <c>https://example.com/img/share.png</c>, which
    /// does not exist (#36).
    /// </remarks>
    /// <param name="value">The URL or path, for example <c>img/share.png</c>.</param>
    /// <param name="origin">The absolute origin, <c>https://example.com</c>, without a trailing slash.</param>
    /// <param name="mount">The Site's path base, <c>""</c> for a root Site or <c>/docs</c>.</param>
    public static string? File(string? value, string origin, string mount)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();

        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("//", StringComparison.Ordinal))
            return trimmed;

        var host = origin.TrimEnd('/');

        return trimmed[0] == '/'
            ? host + trimmed
            : host + mount.TrimEnd('/') + "/" + trimmed;
    }
}
