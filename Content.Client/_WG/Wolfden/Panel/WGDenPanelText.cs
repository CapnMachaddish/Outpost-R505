using System.Globalization;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>How the Wolfden panel writes times, numbers and states.</summary>
public static class WGDenPanelText
{
    /// <summary>When something was, and how long ago.</summary>
    public static string Ago(DateTime? when) => when is { } at && at > DateTime.UnixEpoch ? Loc.GetString("wg-den-panel-ago", ("time", Clock(at)), ("ago", Span(DateTime.UtcNow - at))) : Loc.GetString("wg-den-panel-never");

    /// <summary>When something is due, and how long that still takes.</summary>
    public static string Due(DateTime at)
    {
        var left = at - DateTime.UtcNow;
        return left <= TimeSpan.Zero ? Loc.GetString("wg-den-panel-due-now") : Loc.GetString("wg-den-panel-due-in", ("time", Clock(at)), ("left", Span(left)));
    }

    private static string Clock(DateTime at) => at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Span(TimeSpan span)
    {
        if (span.TotalHours < 1)
            return Loc.GetString("wg-den-panel-span-minutes", ("count", Math.Max(0, (int) span.TotalMinutes)));

        return span.TotalDays < 2
            ? Loc.GetString("wg-den-panel-span-hours", ("count", (int) span.TotalHours))
            : Loc.GetString("wg-den-panel-span-days", ("count", (int) span.TotalDays));
    }

    public static string Number(float number) => number.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>What was typed as a number, or null if it is none. An empty field gives what stands for it.</summary>
    public static float? Typed(string text, float empty)
    {
        text = text.Trim();
        if (text.Length == 0)
            return empty;

        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    public static string State(WGDenZoneState state) => Loc.GetString($"wg-den-panel-state-{state.ToString().ToLowerInvariant()}");

    public static string ColorOf(WGDenZoneState state)
    {
        return state switch
        {
            WGDenZoneState.Awake => WGPanelStyle.Good,
            WGDenZoneState.Asleep => WGPanelStyle.Muted,
            WGDenZoneState.GoingAway => WGPanelStyle.Danger,
            _ => WGPanelStyle.Caution,
        };
    }

    public static string IconOf(WGDenZoneKind kind, bool shared)
    {
        return kind switch
        {
            WGDenZoneKind.Hub => "gem",
            WGDenZoneKind.OtherHub => "hammer",
            WGDenZoneKind.Home => shared ? "house-user" : "house",
            _ => "tree",
        };
    }

    /// <summary>How many are in a zone, and how many of them are bodies whose players are away.</summary>
    public static string People(int players, int people)
    {
        var asleep = Math.Max(0, people - players);
        if (players == 0 && asleep == 0)
            return Loc.GetString("wg-den-panel-nobody");
        if (asleep == 0)
            return Loc.GetString("wg-den-panel-here", ("count", players));

        return players == 0
            ? Loc.GetString("wg-den-panel-asleep", ("count", asleep))
            : Loc.GetString("wg-den-panel-here-and-asleep", ("count", players), ("asleep", asleep));
    }

    public static string Planned(WGDenPlannedRow planned)
    {
        return planned.Missed
            ? Loc.GetString("wg-den-panel-planned-missed", ("event", planned.Event), ("where", planned.Where))
            : Loc.GetString("wg-den-panel-planned-line", ("event", planned.Event), ("where", planned.Where), ("minutes", planned.Minutes));
    }
}
