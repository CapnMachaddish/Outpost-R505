using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Numob;

/// <summary>Alert state, forgetting, herd cohesion and glances.</summary>
public sealed partial class MobSensesSystem
{
    private readonly HashSet<Entity<MobHerdComponent>> _herd = new();

    /// <summary>Sets the alert unless a stronger one is still running, or always when forced.</summary>
    private void SetAlert(EntityUid uid, MobSensesComponent senses, MapCoordinates position, TimeSpan now, MobAlertKind kind,
        bool force = false)
    {
        if (!force && now < senses.AlertUntil && kind < senses.AlertKind)
            return;

        if (now >= senses.AlertUntil || kind > senses.AlertKind)
            Rethink(uid, senses);

        senses.AlertPosition = _ai.Anchor(position);
        senses.AlertKind = kind;
        senses.AlertUntil = now + senses.AlertMemory;
    }

    /// <summary>Gets the mob's running alert.</summary>
    public bool TryGetAlert(EntityUid uid, out MapCoordinates position, out MobAlertKind kind)
    {
        position = MapCoordinates.Nullspace;
        kind = MobAlertKind.Quiet;
        if (!TryComp<MobSensesComponent>(uid, out var senses) || _timing.CurTime >= senses.AlertUntil)
            return false;

        position = _ai.ToMap(senses.AlertPosition);
        kind = senses.AlertKind;
        return true;
    }

    /// <summary>Gives the mob an alert at the position, loud unless another kind is given.</summary>
    public void Alert(EntityUid uid, MapCoordinates position, MobAlertKind kind = MobAlertKind.Loud)
    {
        if (TryComp<MobSensesComponent>(uid, out var senses))
            SetAlert(uid, senses, position, _timing.CurTime, kind);
    }

    /// <summary>Sets the mob's alert kind to loud.</summary>
    public void DowngradeAlert(EntityUid uid)
    {
        if (TryComp<MobSensesComponent>(uid, out var senses))
            senses.AlertKind = MobAlertKind.Loud;
    }

    /// <summary>Ends the mob's alert.</summary>
    public void ClearAlert(EntityUid uid)
    {
        if (TryComp<MobSensesComponent>(uid, out var senses))
            senses.AlertUntil = TimeSpan.Zero;
    }

    /// <summary>Makes the mob forget the target as a known hostile, threat and current hostile.</summary>
    public void Forget(EntityUid uid, EntityUid target)
    {
        if (!TryComp<MobSensesComponent>(uid, out var senses))
            return;

        if (Find(senses.Known, target) is { } entry)
            senses.Known.Remove(entry);

        if (senses.Threat == target)
            senses.ThreatUntil = TimeSpan.Zero;

        if (senses.Hostile == target)
            ClearHostile(uid, senses, Vision(uid), "forgot");
    }

    /// <summary>
    /// Makes the entity, or with none the position alone, the mob's threat until the time, as a wary mob takes what it
    /// watches or runs from. The same threat keeps the later of the two times.
    /// </summary>
    public void SetThreat(Entity<MobSensesComponent> ent, EntityUid? threat, MapCoordinates position, TimeSpan until)
    {
        var now = _timing.CurTime;
        var same = ent.Comp.Threat == threat && now < ent.Comp.ThreatUntil;
        if (!same)
            Rethink(ent, ent.Comp);
        ent.Comp.Threat = threat;
        ent.Comp.ThreatPosition = _ai.Anchor(position);
        if (!same || until > ent.Comp.ThreatUntil)
            ent.Comp.ThreatUntil = until;
    }

    /// <summary>Ends the mob's threat, as a wary mob does once it calms down.</summary>
    public void ClearThreat(EntityUid uid)
    {
        if (TryComp<MobSensesComponent>(uid, out var senses))
            senses.ThreatUntil = TimeSpan.Zero;
    }

    /// <summary>Gets the average position of living herd members of the mob's group in herd range, and the herd's cohesion.</summary>
    public bool TryGetHerdCentre(EntityUid uid, out Vector2 centre, out float cohesion)
    {
        centre = default;
        cohesion = 0f;
        if (!TryComp<MobHerdComponent>(uid, out var herd) || herd.Cohesion <= 0f || !_groups.TryGetKey(uid, out var key))
            return false;

        // Herd mobs in range, not the whole group: every planet mob of one faction is one group.
        var own = _transform.GetMapCoordinates(uid);
        var count = 0;
        _herd.Clear();
        _lookup.GetEntitiesInRange(own, herd.Range, _herd);
        foreach (var other in _herd)
        {
            if (other.Owner == uid
                || !_mobState.IsAlive(other)
                || !_groups.TryGetKey(other, out var theirs)
                || theirs != key)
                continue;

            var at = _transform.GetMapCoordinates(other);
            if (at.MapId != own.MapId || (at.Position - own.Position).LengthSquared() > herd.Range * herd.Range)
                continue;

            centre += at.Position;
            count++;
        }

        if (count == 0)
            return false;

        centre /= count;
        cohesion = herd.Cohesion;
        return true;
    }

    /// <summary>Gets the average heading of friendly moving mobs in herd range, and the share of them that move.</summary>
    public bool TryGetHerdHeading(EntityUid uid, out Vector2 heading, out float movingShare)
    {
        heading = default;
        movingShare = 0f;
        if (!TryComp<MobHerdComponent>(uid, out var herd))
            return false;

        var count = 0;
        var moving = 0;
        _herd.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid), herd.Range, _herd);
        foreach (var other in _herd)
        {
            if (other.Owner == uid || !_mobState.IsAlive(other) || !_faction.IsEntityFriendly(uid, other.Owner))
                continue;

            count++;
            if (!TryComp<PhysicsComponent>(other, out var body)
                || body.LinearVelocity.LengthSquared() < MovingSpeed * MovingSpeed)
                continue;

            moving++;
            heading += Vector2.Normalize(body.LinearVelocity);
        }

        if (moving == 0)
            return false;

        movingShare = (float) moving / count;
        heading = heading.LengthSquared() > 0.01f ? Vector2.Normalize(heading) : Vector2.Zero;
        return true;
    }

    /// <summary>If a glance is due, picks an ally's recent glance, nearest visible creature or random point.</summary>
    public bool TryGlance(EntityUid uid, out MapCoordinates point, out bool follow)
    {
        point = MapCoordinates.Nullspace;
        follow = false;
        if (!TryComp<MobSensesComponent>(uid, out var senses) || senses.GlanceMax <= 0f)
            return false;

        var now = _timing.CurTime;
        if (senses.NextGlance == TimeSpan.Zero)
            senses.NextGlance = now + TimeSpan.FromSeconds(_random.NextFloat(0f, senses.GlanceMax));

        if (now < senses.NextGlance)
            return false;

        var own = _transform.GetMapCoordinates(uid);
        var nearest = senses.GlanceRange;
        _glanced.Clear();
        _lookup.GetEntitiesInRange(own, senses.GlanceRange, _glanced);
        foreach (var other in _glanced)
        {
            if (other.Owner == uid || !_mobState.IsAlive(other, other.Comp))
                continue;

            if (TryComp<MobSensesComponent>(other, out var theirs)
                && theirs.GlanceAt > TimeSpan.Zero
                && now - theirs.GlanceAt <= senses.GlanceFollow
                && _ai.ToMap(theirs.GlancePosition) is var glance
                && glance.MapId == own.MapId
                && _ai.IsAlly(uid, other.Owner))
            {
                point = glance;
                follow = true;
                return true;
            }

            var position = _transform.GetMapCoordinates(other);
            var distance = (position.Position - own.Position).Length();
            if (distance >= nearest || !CanSee(own, position))
                continue;

            nearest = distance;
            point = position;
        }

        if (point.MapId == MapId.Nullspace)
            point = new MapCoordinates(own.Position + _random.NextAngle().ToVec() * senses.GlanceRange, own.MapId);

        return true;
    }

    /// <summary>Schedules the next glance and, unless following, brings nearby allies' glances forward.</summary>
    public void StartGlance(EntityUid uid, MapCoordinates point, bool follow)
    {
        if (!TryComp<MobSensesComponent>(uid, out var senses))
            return;

        var now = _timing.CurTime;
        senses.NextGlance = now + TimeSpan.FromSeconds(_random.NextFloat(senses.GlanceMin, senses.GlanceMax));
        if (follow)
            return;

        senses.GlanceAt = now;
        senses.GlancePosition = _ai.Anchor(point);
        _listeners.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid), senses.AllyRange, _listeners,
            LookupFlags.Uncontained);
        foreach (var ally in _listeners)
        {
            if (ally.Owner == uid || ally.Comp.GlanceMax <= 0f || !_ai.IsAlly(uid, ally.Owner))
                continue;

            var soon = now + TimeSpan.FromSeconds(_random.NextFloat(ally.Comp.CalloutDelayMin, ally.Comp.CalloutDelayMax));
            if (soon < ally.Comp.NextGlance)
                ally.Comp.NextGlance = soon;
        }
    }
}
