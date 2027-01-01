using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Numob;

/// <summary>
/// Squad orders, for members with <see cref="MobSquadComponent.Orders"/>: which allies advance, move, hold back or
/// give covering fire. A member with no squad counts the order-takers of its group within its order range.
/// </summary>
public sealed partial class MobSquadSystem
{
    [Dependency] private MobCoverSystem _cover = default!;

    private readonly HashSet<Entity<MobSquadComponent>> _nearby = new();

    /// <summary>The member's squad component, if it takes part in orders.</summary>
    private bool TryOrders(EntityUid uid, [NotNullWhen(true)] out MobSquadComponent? squad)
    {
        return TryComp(uid, out squad) && squad.Orders;
    }

    /// <summary>The member's current order, None once it has run out.</summary>
    public MobSquadOrderKind GetOrder(EntityUid uid)
    {
        if (!TryOrders(uid, out var squad) || _timing.CurTime >= squad.OrderUntil)
            return MobSquadOrderKind.None;

        return squad.Order;
    }

    /// <summary>Whether the member holds an advance place or may ask for one now.</summary>
    public bool CanAdvance(EntityUid uid)
    {
        if (!TryOrders(uid, out var squad))
            return true;

        var now = _timing.CurTime;
        if (squad.Order != MobSquadOrderKind.None && now < squad.OrderUntil)
            return squad.Order == MobSquadOrderKind.Advance;

        return now >= squad.NextAdvanceCheck;
    }

    /// <summary>Keeps or grants the member an advance place while few enough allies are advancing.</summary>
    public bool MayAdvance(EntityUid uid)
    {
        if (!TryOrders(uid, out var squad))
            return true;

        var now = _timing.CurTime;
        if (squad.Order != MobSquadOrderKind.None && now < squad.OrderUntil)
        {
            if (squad.Order != MobSquadOrderKind.Advance)
                return false;

            squad.OrderUntil = now + squad.AdvanceTime;
            return true;
        }

        if (now < squad.NextAdvanceCheck)
            return false;

        squad.NextAdvanceCheck = now + squad.OrderInterval;
        if (!AdvanceAllowed(uid))
        {
            _ai.Log(uid, MobDecisionKind.AdvanceRefused, null, -1f);
            return false;
        }

        var own = _transform.GetMapCoordinates(uid);
        var advancing = 0;
        Gather((uid, squad), own);
        foreach (var ally in _nearby)
        {
            if (ally.Comp.Order == MobSquadOrderKind.Advance && now < ally.Comp.OrderUntil)
                advancing++;
        }

        if (advancing >= squad.Advancers)
        {
            _ai.Log(uid, MobDecisionKind.AdvanceRefused, own, advancing);
            return false;
        }

        squad.Order = MobSquadOrderKind.Advance;
        squad.OrderUntil = now + squad.AdvanceTime;
        _ai.Log(uid, MobDecisionKind.AdvanceGranted, own, advancing);
        RequestSupport(uid);
        return true;
    }

    /// <summary>Whether the member may move, which is limited by how many nearby allies are moving.</summary>
    public bool CanMove(EntityUid uid)
    {
        if (!TryOrders(uid, out var squad))
            return true;

        var now = _timing.CurTime;
        if (IsMoving((uid, squad), now)
            || _senses.IsRushed(uid)
            || TryComp<MobSensesComponent>(uid, out var senses) && now < senses.ThreatUntil)
            return true;

        Gather((uid, squad), _transform.GetMapCoordinates(uid));
        var moving = 0;
        foreach (var ally in _nearby)
        {
            if (IsMoving(ally, now))
                moving++;
        }

        return moving < (_nearby.Count + 1 >= squad.LargeGroup ? squad.LargeMovers : squad.Movers);
    }

    /// <summary>Marks the member as moving for its move time.</summary>
    public void StartMove(EntityUid uid)
    {
        if (!TryOrders(uid, out var squad))
            return;

        squad.MovingSince = _timing.CurTime;
        squad.MovingUntil = squad.MovingSince + squad.MoveTime;
    }

    /// <summary>Whether the member is in its move time and either just started or still has speed.</summary>
    private bool IsMoving(Entity<MobSquadComponent> ent, TimeSpan now)
    {
        if (now >= ent.Comp.MovingUntil)
            return false;

        return now - ent.Comp.MovingSince < ent.Comp.MoveGrace
               || TryComp<PhysicsComponent>(ent, out var body) && body.LinearVelocity.LengthSquared() > 0.09f;
    }

    /// <summary>Whether the member is holding back for an ally.</summary>
    public bool IsWaiting(EntityUid uid)
    {
        return TryOrders(uid, out var squad) && _timing.CurTime < squad.WaitingUntil;
    }

    /// <summary>Holds the member back for a random wait.</summary>
    public void StartWait(EntityUid uid)
    {
        if (TryOrders(uid, out var squad))
            squad.WaitingUntil = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(squad.WaitMin, squad.WaitMax));
    }

    /// <summary>Ends the member's wait.</summary>
    public void EndWait(EntityUid uid)
    {
        if (TryOrders(uid, out var squad))
            squad.WaitingUntil = TimeSpan.Zero;
    }

    /// <summary>Ends the wait of the nearest waiting ally.</summary>
    public void ReleaseWaiter(EntityUid uid)
    {
        if (!TryOrders(uid, out var squad))
            return;

        var now = _timing.CurTime;
        var own = _transform.GetMapCoordinates(uid);
        Entity<MobSquadComponent>? nearest = null;
        var nearestDistance = float.MaxValue;
        Gather((uid, squad), own);
        foreach (var ally in _nearby)
        {
            if (now >= ally.Comp.WaitingUntil)
                continue;

            var distance = (_transform.GetMapCoordinates(ally).Position - own.Position).Length();
            if (distance >= nearestDistance)
                continue;

            nearestDistance = distance;
            nearest = ally;
        }

        if (nearest != null)
            nearest.Value.Comp.WaitingUntil = TimeSpan.Zero;
    }

    /// <summary>Orders the nearest ally that can fire on the hostile to give covering fire.</summary>
    public void RequestSupport(EntityUid uid)
    {
        var now = _timing.CurTime;
        if (!TryOrders(uid, out var squad) || now < squad.NextRequest)
            return;

        squad.NextRequest = now + squad.OrderInterval;
        if (!TryComp<MobSensesComponent>(uid, out var senses) || senses.Hostile == null)
            return;

        var own = _transform.GetMapCoordinates(uid);
        Entity<MobSquadComponent>? best = null;
        var bestDistance = float.MaxValue;
        Gather((uid, squad), own);
        foreach (var ally in _nearby)
        {
            if (!CanSuppress(ally, now, out var position))
                continue;

            var distance = (position.Position - own.Position).Length();
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = ally;
        }

        if (best == null)
            return;

        Give(best.Value, MobSquadOrderKind.Suppress, squad.SupportTime, now);
        _ai.Log(best.Value, MobDecisionKind.OrderSuppress, own);
    }

    /// <summary>Whether a squad mate, or with no squad a nearby ally, is reloading.</summary>
    public bool AllyReloading(EntityUid uid)
    {
        if (!TryOrders(uid, out var squad))
            return false;

        var now = _timing.CurTime;
        Gather((uid, squad), _transform.GetMapCoordinates(uid));
        foreach (var ally in _nearby)
        {
            if (TryComp<MobInventoryComponent>(ally, out var inventory) && now < inventory.ReloadAt)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gathers the member's living squad mates that take orders within its squad range, or with no squad the living
    /// order-takers of its group (<see cref="MobGroupSystem"/>) within its order range.
    /// </summary>
    private void Gather(Entity<MobSquadComponent> ent, MapCoordinates own)
    {
        _nearby.Clear();
        if (TryGetGroup(ent, out var group))
        {
            AddNearby(group.Members, ent, own, ent.Comp.SquadRange);
            return;
        }

        if (!_registry.TryGetKey(ent, out var key))
            return;

        AddNearby(_registry.Members(key), ent, own, ent.Comp.OrderRange);
    }

    /// <summary>Adds the living order-takers among the members, other than the mob, within the range.</summary>
    private void AddNearby(IReadOnlyList<EntityUid> members, EntityUid self, MapCoordinates own, float range)
    {
        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member == self || !TryOrders(member, out var squad) || !_mobState.IsAlive(member))
                continue;

            var at = _transform.GetMapCoordinates(member);
            if (at.MapId == own.MapId && (at.Position - own.Position).Length() <= range)
                _nearby.Add((member, squad));
        }
    }

    /// <summary>Whether the free ally has a loaded gun and sees the hostile or a clear shot where last seen.</summary>
    private bool CanSuppress(Entity<MobSquadComponent> ally, TimeSpan now, out MapCoordinates position)
    {
        position = MapCoordinates.Nullspace;
        if (ally.Comp.Order != MobSquadOrderKind.None && now < ally.Comp.OrderUntil
            || now < ally.Comp.NextOrder
            || !TryComp<MobSensesComponent>(ally, out var senses)
            || senses.Hostile == null
            || !_combat.HasGun(ally)
            || _combat.HasEmptyGun(ally))
            return false;

        var lastSeen = _ai.ToMap(senses.LastSeenPosition);
        if (lastSeen.MapId == MapId.Nullspace)
            return false;

        position = _transform.GetMapCoordinates(ally);
        if (senses.HostileVisible)
            return ally.Comp.SlotTarget == null || now >= ally.Comp.SlotUntil;

        return _cover.IsExposed(lastSeen, position)
            && !_senses.AllyInFireLine(ally, position, lastSeen);
    }

    private static void Give(Entity<MobSquadComponent> ent, MobSquadOrderKind kind, TimeSpan duration, TimeSpan now)
    {
        ent.Comp.Order = kind;
        ent.Comp.OrderUntil = now + duration;
        ent.Comp.NextOrder = ent.Comp.OrderUntil + ent.Comp.OrderCooldown;
    }

    /// <summary>Orders a member to give covering fire for a time.</summary>
    public void Suppress(EntityUid uid, TimeSpan duration)
    {
        if (TryOrders(uid, out var squad))
            Give((uid, squad), MobSquadOrderKind.Suppress, duration, _timing.CurTime);
    }

    /// <summary>Clears the member's order.</summary>
    public void ClearOrder(EntityUid uid)
    {
        if (TryOrders(uid, out var squad))
            squad.Order = MobSquadOrderKind.None;
    }
}
