using Content.Shared.Buckle.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.StationAi;

namespace Content.Shared._WG.Cockpit;

/// <summary>Uses replicated piloting and buckle state to gate the cockpit presentation.</summary>
public sealed class SharedWGCockpitSystem : EntitySystem
{
    /// <summary>Requires the current helm and an enabled seat on the same live grid. An AI flies from its core instead of a seat.</summary>
    public bool CanEnter(EntityUid? actor, EntityUid? console)
    {
        return actor is { } pilot && console is { } helm &&
            !TerminatingOrDeleted(pilot) && !TerminatingOrDeleted(helm) &&
            (!TryComp<MobStateComponent>(pilot, out var state) || state.CurrentState == MobState.Alive) &&
            TryComp<PilotComponent>(pilot, out var piloting) && piloting.Console == helm &&
            Station(pilot) is { } station &&
            TryComp(station, out TransformComponent? stationTransform) &&
            TryComp(helm, out TransformComponent? consoleTransform) &&
            stationTransform.GridUid is { } grid && grid == consoleTransform.GridUid;
    }

    /// <summary>What a pilot flies from: an enabled seat, or an AI in its core. Null when they have neither.</summary>
    private EntityUid? Station(EntityUid pilot)
    {
        if (HasComp<StationAiHeldComponent>(pilot))
            return pilot;

        return TryComp<BuckleComponent>(pilot, out var buckle) && buckle.BuckledTo is { } seat &&
            !TerminatingOrDeleted(seat) && HasComp<WGCockpitSeatComponent>(seat) &&
            TryComp<StrapComponent>(seat, out var strap) && strap.Enabled
                ? seat : null;
    }
}
