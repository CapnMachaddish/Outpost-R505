namespace Content.Server._WG.Audio.InternetSound;

/// <summary>Decides which songs players get a link to: only those from a site on the server's list.</summary>
public static class InternetSoundLinkHosts
{
    /// <summary>
    /// True when the link's host is on a comma-separated list, or a subdomain of one that is, such as an artist's
    /// page on bandcamp.com.
    /// </summary>
    public static bool Allows(string hosts, Uri uri)
    {
        var host = uri.IdnHost.TrimEnd('.');
        foreach (var allowed in hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (host.Equals(allowed, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
