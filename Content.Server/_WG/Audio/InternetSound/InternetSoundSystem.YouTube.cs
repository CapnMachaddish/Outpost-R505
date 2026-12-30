using System.IO;
using Content.Shared._WG.CCVar;

namespace Content.Server._WG.Audio.InternetSound;

public sealed partial class InternetSoundSystem
{
    private readonly InternetSoundYouTubeGuard _youTube = new();

    /// <summary>How long YouTube links stay paused after the bot check, or zero.</summary>
    public TimeSpan YouTubePauseRemaining => _youTube.Remaining(_timing.RealTime);

    /// <summary>True when a cookie file is configured and present.</summary>
    public bool YouTubeCookiesAvailable
    {
        get
        {
            var path = _cfg.GetCVar(InternetSoundCVars.YtDlpCookies);
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
        }
    }

    /// <summary>Lifts a YouTube pause early.</summary>
    public void ClearYouTubePause()
    {
        _youTube.Clear();
        Log.Info("YouTube pause lifted by hand.");
    }

    /// <summary>
    /// Checks a link against the YouTube pause. False with a loc string when it must wait; otherwise says whether
    /// it goes with cookies.
    /// </summary>
    private bool AllowYouTube(Uri uri, out bool useCookies, out string? error)
    {
        useCookies = false;
        error = null;

        if (!InternetSoundYouTubeGuard.IsYouTube(uri))
            return true;

        var decision = _youTube.Decide(_timing.RealTime, YouTubeCookiesAvailable,
            _cfg.GetCVar(InternetSoundCVars.YtDlpCookiesAlways));

        if (decision.Refuse)
        {
            error = Loc.GetString("wg-internet-sound-youtube-paused", ("minutes", Minutes(decision.Remaining)));
            return false;
        }

        useCookies = decision.UseCookies;
        return true;
    }

    /// <summary>
    /// The message for a failed fetch. A bot check also pauses YouTube links. Main thread only.
    /// </summary>
    private string FailureMessage(InternetSoundDownloader.FetchException e, bool usedCookies)
    {
        if (e.LocKey != InternetSoundDownloader.BotCheckKey)
            return Loc.GetString(e.LocKey, ("detail", e.Message));

        var now = _timing.RealTime;
        var cooldown = TimeSpan.FromSeconds(Math.Max(0, _cfg.GetCVar(InternetSoundCVars.YouTubeCooldown)));
        var wasPaused = _youTube.Remaining(now) > TimeSpan.Zero;
        _youTube.Blocked(now, cooldown, usedCookies);

        // The panel watches for this line; keep its wording.
        if (!wasPaused || usedCookies)
        {
            Log.Warning($"YouTube bot check{(usedCookies ? " with cookies" : string.Empty)}: " +
                        $"YouTube links paused for {_youTube.Remaining(now).TotalSeconds:0} s.");
        }

        return Loc.GetString(usedCookies ? "wg-internet-sound-error-bot-check-cookies" : "wg-internet-sound-error-bot-check",
            ("minutes", Minutes(_youTube.Remaining(now))));
    }

    private static int Minutes(TimeSpan time) => Math.Max(1, (int) Math.Ceiling(time.TotalMinutes));
}
