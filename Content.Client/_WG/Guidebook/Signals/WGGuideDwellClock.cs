using Content.Shared._WG.Guidebook.Signals;

namespace Content.Client._WG.Guidebook.Signals;

/// <summary>
/// Times how long one page stays on show. Each change of page, the home page or the window closing ends the view; a
/// view shorter than <see cref="WGGuideSignalRules.MinViewSeconds"/> is dropped and a longer one capped at
/// <see cref="WGGuideSignalRules.MaxViewSeconds"/>. Showing the page already being timed (a jump to one of its
/// sections) carries on with the same view.
/// </summary>
public sealed class WGGuideDwellClock
{
    private string? _page;
    private TimeSpan _start;

    /// <summary>The page being timed, or null.</summary>
    public string? Page => _page;

    /// <summary>A page came on show. Returns the view this ended, if it counts.</summary>
    public WGGuideView? Show(string page, TimeSpan now)
    {
        if (_page == page)
            return null;

        var ended = Stop(now);
        _page = page;
        _start = now;
        return ended;
    }

    /// <summary>No page is on show any more. Returns the view this ended, if it counts.</summary>
    public WGGuideView? Stop(TimeSpan now)
    {
        if (_page is not { } page)
            return null;

        _page = null;
        if (WGGuideSignalRules.ViewSeconds((now - _start).TotalSeconds) is not { } seconds)
            return null;

        return new WGGuideView { Page = page, Seconds = seconds };
    }
}
