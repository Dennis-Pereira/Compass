namespace Compass.Dbn.Discovery;

/// <summary>URI checks for remote-supplied SMP and AS4 addresses.</summary>
internal static class DbnUriValidator
{
    /// <summary>
    /// SMP Profile v1.0 §4.1: SMP services MUST use HTTPS on the standard port 443. A base URI carries no user info,
    /// query or fragment. A trailing slash is added so relative SMP resource paths extend (not replace) its path.
    /// </summary>
    public static bool TryCreateSmpBaseUri(string? value, out Uri uri)
    {
        uri = null!;
        if (!TryCreateHttpUri(value, out var candidate) || candidate.Scheme != Uri.UriSchemeHttps || candidate.Port != 443
            || candidate.Query.Length > 0 || candidate.Fragment.Length > 0)
        {
            return false;
        }

        var text = candidate.GetLeftPart(UriPartial.Path);
        uri = new Uri(text.EndsWith('/') ? text : text + "/", UriKind.Absolute);
        return true;
    }

    /// <summary>
    /// AS4 AddressURI (SMP Profile v1.0 §5.3: "the absolute URL where business documents ... shall be sent"). Neither the
    /// DBN AS4 Profile v1.0, the DBN SMP Profile v1.0 nor BDXR AS4 v1.0 mandates HTTPS for it, so http and https are
    /// accepted; any other scheme (file, ftp, data, ...) is refused.
    /// </summary>
    public static bool TryCreateAs4Endpoint(string? value, out Uri uri) => TryCreateHttpUri(value, out uri);

    private static bool TryCreateHttpUri(string? value, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var candidate)
            || (candidate.Scheme != Uri.UriSchemeHttps && candidate.Scheme != Uri.UriSchemeHttp)
            || candidate.UserInfo.Length > 0
            || string.IsNullOrEmpty(candidate.Host)
            || candidate.HostNameType == UriHostNameType.Unknown)
        {
            return false;
        }

        uri = candidate;
        return true;
    }
}
