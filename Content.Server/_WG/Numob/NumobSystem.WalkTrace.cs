using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Server.Atmos.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Movement.Components;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    /// <summary>Each traced mob's steering status at the last look, to trace a walk failure once.</summary>
    private readonly Dictionary<EntityUid, SteeringStatus> _walkStatus = new();

    /// <summary>
    /// Traces why a walk failed, once each time the mob's steering turns to no path: the path search gave up, the mob
    /// can't move, the path ran out short, or the next node and what blocks it.
    /// </summary>
    private void TraceWalk(EntityUid uid)
    {
        if (!_trace || !TryComp<NPCSteeringComponent>(uid, out var steering))
        {
            _walkStatus.Remove(uid);
            return;
        }

        if (_walkStatus.Count >= 4096)
            _walkStatus.Clear();
        var was = _walkStatus.GetValueOrDefault(uid, SteeringStatus.Moving);
        _walkStatus[uid] = steering.Status;
        if (steering.Status != SteeringStatus.NoPath || was == SteeringStatus.NoPath)
            return;

        DescribeWalk(uid, steering);
    }

    /// <summary>
    /// Traces a walk whose steering goes with no path before the next look sees it, as when its move step fails on
    /// the tick the path gave out.
    /// </summary>
    public void TraceSteeringEnd(EntityUid uid, NPCSteeringComponent steering)
    {
        if (!_trace || steering.Status != SteeringStatus.NoPath || !HasComp<NumobComponent>(uid))
            return;

        if (_walkStatus.Remove(uid, out var was) && was == SteeringStatus.NoPath)
            return;

        DescribeWalk(uid, steering);
    }

    /// <summary>Traces why the mob's walk has no path.</summary>
    private void DescribeWalk(EntityUid uid, NPCSteeringComponent steering)
    {
        var xform = Transform(uid);
        var far = xform.Coordinates.TryDistance(EntityManager, steering.Coordinates, out var distance)
            ? $"{distance:0.0}"
            : "other grid";
        string reason;
        if (TerminatingOrDeleted(steering.Coordinates.EntityId))
            reason = "target gone";
        else if (TryComp<InputMoverComponent>(uid, out var mover) && !mover.CanMove)
            reason = "can't move";
        // Set on the tick the stuck check gave up on the walk.
        else if (TryComp<MobSensesComponent>(uid, out var senses)
                 && senses.DetourUntil - TimeSpan.FromSeconds(senses.StuckDetour) == _timing.CurTime)
            reason = $"stuck {senses.StuckTime:0.#} s within {senses.StuckDistance:0.#} tiles";
        else if (steering.FailedPathCount >= NPCSteeringComponent.FailedPathLimit)
            reason = $"path search failed {steering.FailedPathCount} times";
        else if (steering.CurrentPath.Count == 0)
            reason = steering.Pathfind
                ? "path still searching"
                : $"path ran out, speed {CompOrNull<MovementSpeedModifierComponent>(uid)?.CurrentSprintSpeed ?? 0f:0.0}, "
                  + $"no progress for {(_timing.CurTime - steering.LastStuckTime).TotalSeconds:0.0} s";
        else
        {
            var node = steering.CurrentPath.Peek();
            var blocker = "";
            foreach (var ent in _lookup.GetEntitiesIntersecting(node.Coordinates, LookupFlags.Static))
            {
                if (ent == uid || !HasComp<DoorComponent>(ent) && !HasComp<AirtightComponent>(ent))
                    continue;
                blocker = $", at it {ToPrettyString(ent)}";
                break;
            }

            reason = $"blocked at next node {node.Coordinates.Position:0.0} ({node.Data.Flags}){blocker}";
        }

        TraceNote(uid, "walk", $"failed: {reason}, target {far} off, path {steering.CurrentPath.Count}");
    }
}
