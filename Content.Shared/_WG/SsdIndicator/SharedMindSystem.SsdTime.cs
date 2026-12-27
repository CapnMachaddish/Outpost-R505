using Content.Shared._WG.SsdIndicator;
using Content.Shared.Examine;
using Robust.Shared.Timing;

namespace Content.Shared.Mind;

public abstract partial class SharedMindSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;

    /// <summary>Adds roughly how long an SSD body's player has been gone to its close examine (#1321).</summary>
    private void WgExamineSsdTime(EntityUid uid, ExaminedEvent args)
    {
        if (!TryComp<WGSsdSinceComponent>(uid, out var since))
            return;

        var minutes = (_wgTiming.CurTime - since.Since).TotalMinutes;
        var key = minutes switch
        {
            < 5 => "wg-ssd-examine-under-5",
            < 15 => "wg-ssd-examine-5-15",
            < 30 => "wg-ssd-examine-15-30",
            _ => "wg-ssd-examine-over-30",
        };
        args.PushMarkup($"[color=yellow]{Loc.GetString(key, ("ent", uid))}[/color]");
    }
}
