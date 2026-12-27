namespace Content.Server._WG.Audio.InternetSound;

/// <summary>
/// Tracks YouTube's "confirm you're not a bot" refusals. After one, YouTube links wait out a cooldown rather than
/// retrying from a flagged address, or go with the server's sign-in cookies when it has some.
/// </summary>
public sealed class InternetSoundYouTubeGuard
{
    private TimeSpan _blockedUntil;
    private bool _cookiesRefused;

    /// <summary>What to do with one YouTube request.</summary>
    public readonly record struct Decision(bool Refuse, bool UseCookies, TimeSpan Remaining);

    /// <summary>True for youtube.com and its subdomains (music, m), youtu.be and youtube-nocookie.com.</summary>
    public static bool IsYouTube(Uri uri)
    {
        var host = uri.Host.ToLowerInvariant().TrimEnd('.');
        return host is "youtube.com" or "youtu.be" or "youtube-nocookie.com"
               || host.EndsWith(".youtube.com") || host.EndsWith(".youtube-nocookie.com");
    }

    /// <summary>True when yt-dlp's error output is YouTube's bot check, as opposed to a private or missing video.</summary>
    public static bool IsBotCheck(string error)
    {
        // YouTube writes the apostrophe either way, and Windows code pages can mangle it.
        return error.Contains("not a bot", StringComparison.OrdinalIgnoreCase)
               && error.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>How long YouTube links stay paused, or zero.</summary>
    public TimeSpan Remaining(TimeSpan now) => _blockedUntil > now ? _blockedUntil - now : TimeSpan.Zero;

    /// <summary>
    /// Decides a YouTube request. <paramref name="cookiesAvailable"/>: a cookie file is configured and present.
    /// <paramref name="cookiesAlways"/>: use it on every YouTube request, not only while paused.
    /// </summary>
    public Decision Decide(TimeSpan now, bool cookiesAvailable, bool cookiesAlways)
    {
        var remaining = Remaining(now);
        if (remaining == TimeSpan.Zero)
            return new Decision(false, cookiesAvailable && cookiesAlways, TimeSpan.Zero);

        // Paused: cookies are the one way through, unless they were turned away during this pause too.
        if (cookiesAvailable && !_cookiesRefused)
            return new Decision(false, true, remaining);

        return new Decision(true, false, remaining);
    }

    /// <summary>Records a bot check. Pauses YouTube for <paramref name="cooldown"/> from now, never shortening a pause.</summary>
    public void Blocked(TimeSpan now, TimeSpan cooldown, bool withCookies)
    {
        if (_blockedUntil <= now)
            _cookiesRefused = false;

        if (now + cooldown > _blockedUntil)
            _blockedUntil = now + cooldown;

        _cookiesRefused |= withCookies;
    }

    /// <summary>Lifts a pause early.</summary>
    public void Clear()
    {
        _blockedUntil = TimeSpan.Zero;
        _cookiesRefused = false;
    }
}
