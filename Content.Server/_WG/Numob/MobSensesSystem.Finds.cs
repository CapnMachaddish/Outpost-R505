using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

public sealed partial class MobSensesSystem
{
    [Dependency] private SharedDoorSystem _door = default!;

    private static readonly TimeSpan FindInterval = TimeSpan.FromSeconds(2);

    /// <summary>How long an airlock must stand open before a patrolling mob takes it for left open.</summary>
    private static readonly TimeSpan DoorOpenTime = TimeSpan.FromSeconds(8);

    private const float DoorLookRange = 5f;
    private const float DoorCloseRange = 1.5f;

    private readonly HashSet<Entity<AirlockComponent>> _airlocks = new();
    private readonly List<EntityUid> _shutDoors = new();

    /// <summary>
    /// A calm mob looks for an ally's body nobody has found, and a patrolling one for an airlock left open on its
    /// grid. A body raises the alarm. An open airlock is looked at, then closed.
    /// </summary>
    private void Find(Entity<MobSensesComponent> ent, MapCoordinates own, float vision, TimeSpan now)
    {
        ent.Comp.NextFind = now + FindInterval;
        var patrols = HasComp<MobPatrolComponent>(ent);
        if (!_patrol.TryGet(ent, out var record))
        {
            // Only a patrolling mob opens its grid's record.
            if (!patrols)
                return;

            record = _patrol.Get(ent);
        }
        for (var i = record.Bodies.Count - 1; i >= 0; i--)
        {
            var body = record.Bodies[i];
            if (!Exists(body) || _mobState.IsAlive(body))
            {
                record.Bodies.RemoveAt(i);
                continue;
            }

            var position = _transform.GetMapCoordinates(body);
            if (position.MapId != own.MapId
                || (position.Position - own.Position).Length() > vision
                || !_faction.IsEntityFriendly(ent.Owner, body)
                || !CanSee(own, position))
                continue;

            record.Bodies.RemoveAt(i);
            _ai.Log(ent, MobDecisionKind.Found, position);
            _bark.TryBark(ent, MobBarkKind.ManDown);
            ent.Comp.TenseUntil = now + ent.Comp.TenseTime;
            _memory.Lost(ent);
            SetAlert(ent, ent.Comp, position, now, MobAlertKind.Loud, true);
            AlertAllies(ent, position, null, now);
            return;
        }

        if (!patrols || Transform(ent).GridUid is not { } grid)
            return;

        // A door seen shut is kept with no time, so only a door that was shut and then left open counts.
        _shutDoors.Clear();
        foreach (var (door, seen) in record.Doors)
        {
            if (!TryComp<DoorComponent>(door, out var state) || state.State != DoorState.Open && seen.Seen != TimeSpan.Zero)
                _shutDoors.Add(door);
        }

        foreach (var door in _shutDoors)
        {
            if (HasComp<DoorComponent>(door))
                record.Doors[door] = (TimeSpan.Zero, false);
            else
                record.Doors.Remove(door);
        }

        _airlocks.Clear();
        _lookup.GetEntitiesInRange(own, DoorLookRange, _airlocks);
        foreach (var airlock in _airlocks)
        {
            var xform = Transform(airlock);
            if (xform.GridUid != grid || !TryComp<DoorComponent>(airlock, out var door))
                continue;

            if (door.State != DoorState.Open)
            {
                record.Doors[airlock] = (TimeSpan.Zero, false);
                continue;
            }

            if (!record.Doors.TryGetValue(airlock, out var seen) || seen.Seen == TimeSpan.Zero)
            {
                record.Doors[airlock] = (now, seen.Seen != TimeSpan.Zero || !record.Doors.ContainsKey(airlock));
                continue;
            }

            var position = _transform.GetMapCoordinates(airlock, xform);
            if (now - seen.Seen < DoorOpenTime || !CanSee(own, position))
                continue;

            if ((position.Position - own.Position).Length() <= DoorCloseRange)
            {
                if (_door.TryClose(airlock, door, ent))
                    record.Doors[airlock] = (TimeSpan.Zero, false);
                else
                    record.Doors[airlock] = (seen.Seen, true);

                continue;
            }

            if (seen.Alerted)
                continue;

            record.Doors[airlock] = (seen.Seen, true);
            _ai.Log(ent, MobDecisionKind.Found, position);
            SetAlert(ent, ent.Comp, position, now, MobAlertKind.Quiet, true);
            return;
        }
    }
}
