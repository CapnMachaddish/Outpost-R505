using Content.Shared._WG.AdBeacon;
using Content.Shared._WG.Hailing;
using Robust.Shared.Timing;

namespace Content.Client._WG.AdBeacon;

/// <summary>What this player may see of a console's broadcasts, for the hail key, strip and window.</summary>
public sealed partial class WGHelmBroadcastSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How long a new broadcast stays on the hail key and strip.</summary>
    public static readonly TimeSpan ShowTime = TimeSpan.FromSeconds(30);

    /// <summary>A console's broadcasts, oldest first. None while its ship has Block Ads on.</summary>
    public IReadOnlyList<WGHelmBroadcast> GetBroadcasts(EntityUid? console)
    {
        return BlocksAds(console) ? Array.Empty<WGHelmBroadcast>() : GetReceived(console);
    }

    /// <summary>A console's broadcasts, oldest first, whether or not its ship has Block Ads on.</summary>
    public IReadOnlyList<WGHelmBroadcast> GetReceived(EntityUid? console)
    {
        return TryComp<WGHelmBroadcastsComponent>(console, out var comp) ? comp.Broadcasts : Array.Empty<WGHelmBroadcast>();
    }

    /// <summary>Whether the ship a console stands on has Block Ads on.</summary>
    public bool BlocksAds(EntityUid? console)
    {
        return TryComp(console, out TransformComponent? xform) && HasComp<WGShipBlockAdsComponent>(xform.GridUid);
    }

    /// <summary>The broadcast for the hail key and strip to show. None while the console has a hail or call.</summary>
    public WGHelmBroadcast? GetOnShow(EntityUid? console)
    {
        var broadcasts = GetBroadcasts(console);
        if (broadcasts.Count == 0 || HasComp<HailConsoleComponent>(console))
            return null;

        var newest = broadcasts[^1];
        return newest.DuringCall || _timing.CurTime - newest.Time > ShowTime ? null : newest;
    }
}
