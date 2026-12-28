using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipAi;

/// <summary>Keeps <see cref="WGAiOwnedShipComponent"/> on the body each AI's player is in, while the AI owns a ship.</summary>
public sealed partial class WGAiOwnedShipSystem : EntitySystem
{
    /// <summary>How often it is looked up again: the ship can be sold or renamed, and the AI moves between bodies.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private WGAiDeedSystem _deeds = default!;

    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;

        var owners = new Dictionary<EntityUid, string>();
        var ais = EntityQueryEnumerator<StationAiHeldComponent>();
        while (ais.MoveNext(out var ai, out _))
        {
            // Only a body with a player in it: the component goes to its owner alone, and is sent as it is added.
            if (_stationAi.WGBodyOf(ai) is var body && HasComp<ActorComponent>(body) && ShipOf(ai) is { } ship)
                owners[body] = ship;
        }

        var gone = new List<EntityUid>();
        var told = AllEntityQuery<WGAiOwnedShipComponent>();
        while (told.MoveNext(out var body, out _))
        {
            if (!owners.ContainsKey(body))
                gone.Add(body);
        }

        foreach (var body in gone)
            RemComp<WGAiOwnedShipComponent>(body);

        foreach (var (body, ship) in owners)
        {
            var comp = EnsureComp<WGAiOwnedShipComponent>(body);
            if (comp.Ship == ship)
                continue;

            comp.Ship = ship;
            Dirty(body, comp);
        }
    }

    /// <summary>The name of the ship on the deed card in an AI's core, or null.</summary>
    private string? ShipOf(EntityUid ai)
    {
        return _deeds.TryGetCard(ai, out var card)
               && CompOrNull<ShuttleDeedComponent>(card)?.ShuttleUid is { } ship
               && !TerminatingOrDeleted(ship)
            ? Name(ship)
            : null;
    }
}
