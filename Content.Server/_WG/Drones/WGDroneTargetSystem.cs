using Content.Server._Mono.Drone.Components;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters.Components;
using Content.Server.Physics.Controllers;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.GameTicking;
using Robust.Shared.Timing;

namespace Content.Server._WG.Drones;

/// <summary>Wild drones ignore idle player hulls and contracts' wrecks. Recent operation keeps a ship exposed during boarding.</summary>
public sealed partial class WGDroneTargetSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _exposed = new();
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _exposed.Clear());
    }

    /// <summary>Outgoing ship fire counts even if the last crew member has already left.</summary>
    internal void RecordActivity(EntityUid grid)
    {
        if (PlayerHull(grid))
            _exposed[grid] = _timing.CurTime + Grace;
    }

    private bool PlayerHull(EntityUid grid) =>
        (HasComp<ShipOwnershipComponent>(grid) || HasComp<VesselComponent>(grid) || HasComp<WGContractWreckComponent>(grid))
        && !HasComp<WGEncounterGridComponent>(grid) && !HasComp<HostileDroneGridComponent>(grid);

    /// <summary>Recheck saved HTN targets as well as new candidates. EVA targets and other controllers are unaffected.</summary>
    internal bool Ignore(EntityUid? attacker, EntityUid? target)
    {
        if (!HasComp<HostileDroneGridComponent>(attacker) || target is not { } grid || !PlayerHull(grid))
            return false;

        if (CompOrNull<PilotedShuttleComponent>(grid)?.ActiveSources > 0)
            RecordActivity(grid);
        return _timing.CurTime >= _exposed.GetValueOrDefault(grid);
    }

    internal bool IgnoreTarget(EntityUid? attacker, EntityUid target) =>
        HasComp<HostileDroneGridComponent>(attacker) && !TerminatingOrDeleted(target)
        && Ignore(attacker, Transform(target).GridUid);

    /// <summary>Refresh attendance once per second, including crew on a docked neighbour.</summary>
    internal void ObserveCrew(HashSet<EntityUid> crewed)
    {
        var now = _timing.CurTime;
        foreach (var grid in crewed)
        {
            if (PlayerHull(grid))
                _exposed[grid] = now + Grace;
        }

        foreach (var (grid, until) in _exposed)
        {
            if (until <= now || TerminatingOrDeleted(grid))
                _exposed.Remove(grid);
        }
    }
}
