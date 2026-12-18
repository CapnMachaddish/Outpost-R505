using System.Numerics;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Damage.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared._Crescent.ShipShields;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Stealth.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Numob;

/// <summary>Threat reads and line-of-fire checks: gun threats, rushes, stealth, and allies in the way.</summary>
public sealed partial class MobSensesSystem
{
    /// <summary>Lists the positions of known armed hostiles other than the one at the primary position.</summary>
    public void GetGunThreats(EntityUid uid, MapCoordinates primary, int max, List<MapCoordinates> into)
    {
        into.Clear();
        if (!TryComp<MobSensesComponent>(uid, out var senses))
            return;

        foreach (var entry in senses.Known)
        {
            if (into.Count >= max)
                return;

            if (entry.Weapon != MobThreatWeapon.Gun)
                continue;

            var position = _ai.ToMap(entry.Position);
            if (position.MapId != primary.MapId || (position.Position - primary.Position).Length() < 0.5f)
                continue;

            into.Add(position);
        }
    }

    /// <summary>
    /// Whether the mob's hostile was moving away from it a moment ago and nobody has just hit the mob.
    /// </summary>
    public bool IsLeaving(EntityUid uid)
    {
        var now = _timing.CurTime;
        return Sense(uid) is { Hostile: not null } senses && now < senses.LeavingUntil && now >= senses.ThreatUntil;
    }

    /// <summary>Whether a hostile charged the mob recently, by its last sense pass.</summary>
    public bool IsRushed(EntityUid uid)
    {
        return Sense(uid) is { } senses && _timing.CurTime < senses.RushedUntil;
    }

    /// <summary>The kind of weapon the entity is or holds: gun, melee or none.</summary>
    private MobThreatWeapon GetWeapon(EntityUid uid)
    {
        if (HasComp<GunComponent>(uid))
            return MobThreatWeapon.Gun;

        if (!TryComp<HandsComponent>(uid, out var hands))
            return MobThreatWeapon.None;

        var weapon = MobThreatWeapon.None;
        foreach (var hand in hands.Hands.Values)
        {
            if (hand.HeldEntity is not { } held)
                continue;

            if (HasComp<GunComponent>(held))
                return MobThreatWeapon.Gun;

            if (HasComp<MeleeWeaponComponent>(held))
                weapon = MobThreatWeapon.Melee;
        }

        return weapon;
    }

    /// <summary>Whether the entity's stealth visibility is below the threshold, unless <see cref="Reveal"/> shows it.</summary>
    public bool IsStealthed(EntityUid uid, float threshold)
    {
        return threshold > 0f
            && TryComp<StealthComponent>(uid, out var stealth)
            && _stealth.GetVisibility(uid, stealth) < threshold
            && !IsRevealed(uid);
    }

    private float Vision(EntityUid uid)
    {
        if (!TryComp<HTNComponent>(uid, out var htn))
            return 0f;

        return htn.Blackboard.GetValueOrDefault<float>(htn.Blackboard.GetVisionRadiusKey(EntityManager), EntityManager);
    }

    /// <summary>Gets the position of the mob's recent threat, else of its hostile.</summary>
    public bool TryGetThreatPosition(EntityUid uid, out MapCoordinates position)
    {
        position = MapCoordinates.Nullspace;
        if (Sense(uid) is not { } senses)
            return false;

        if (_timing.CurTime < senses.ThreatUntil)
        {
            position = Exists(senses.Threat) ? _transform.GetMapCoordinates(senses.Threat.Value) : _ai.ToMap(senses.ThreatPosition);
            return true;
        }

        position = _ai.ToMap(senses.HostilePosition);
        return senses.Hostile != null;
    }

    /// <summary>Whether any node of the path comes closer to the threat than the distance.</summary>
    public bool PathApproaches(PathResultEvent path, MapCoordinates threat, float minDistance)
    {
        foreach (var node in path.Path)
        {
            if ((_transform.ToMapCoordinates(node.Coordinates).Position - threat.Position).Length() < minDistance)
                return true;
        }

        return false;
    }

    private const float WallEdge = 0.35f;

    /// <summary>Wall rays the running sense pass may still cast for its fire line checks; below zero outside one.</summary>
    private int _fireLineRays = -1;

    /// <summary>Whether an ally blocks a shot, with the mob's aim settings, or the defaults when it has none.</summary>
    public bool AllyInFireLine(EntityUid uid, MapCoordinates from, MapCoordinates to, MobAimComponent? aim, float bulletSpeed, float minSpread = 0f, bool checkPassThrough = false)
    {
        var range = aim?.FireLineRange ?? MobAimComponent.DefaultFireLineRange;
        var spread = aim?.FireLineSpread ?? MobAimComponent.DefaultFireLineSpread;
        var body = aim?.FireLineBody ?? MobAimComponent.DefaultFireLineBody;
        var lead = aim?.FireLineLead ?? MobAimComponent.DefaultFireLineLead;
        var contact = aim?.FireLineContact ?? MobAimComponent.DefaultFireLineContact;
        var melee = aim?.FireLineMelee ?? MobAimComponent.DefaultFireLineMelee;
        return AllyInFireLine(uid, from, to, range, MathF.Max(spread, minSpread), body, lead, contact, bulletSpeed, melee, checkPassThrough);
    }

    /// <summary>Whether a living ally stands in or moves into the line of fire, and no wall shields it.</summary>
    public bool AllyInFireLine(EntityUid uid, MapCoordinates from, MapCoordinates to, float range = 0f, float spread = 0f, float body = 0f, float lead = 0f, float contact = 0f, float bulletSpeed = 0f, float melee = 0f, bool checkPassThrough = false)
    {
        var delta = to.Position - from.Position;
        var length = delta.Length();
        if (from.MapId != to.MapId || length < 0.01f)
            return false;

        var direction = delta / length;
        length = MathF.Max(length, range);
        if (body <= 0f)
            return AllyOnRay(uid, from.MapId, from.Position, direction, length);

        // A cone that widens by spread, plus each ally's movement over the lead time and bullet flight.
        var slope = MathF.Tan(MathHelper.DegreesToRadians(spread));
        var reach = MaxAllySpeed * (lead + (bulletSpeed > 0f ? length / bulletSpeed : 0f));
        var margin = MathF.Min(length, MathF.Max(body + slope * length + reach, MathF.Max(contact, melee)));
        var end = from.Position + direction * length;
        _fireLine.Clear();
        // A mob inside a container can't stand in the line, and walking every inventory is most of the cost.
        _lookup.GetEntitiesIntersecting(from.MapId, Box2.FromTwoPoints(from.Position, end).Enlarged(margin), _fireLine,
            LookupFlags.Uncontained);
        var spare = SparesSurrendered(uid);
        foreach (var ally in _fireLine)
        {
            // A surrendered mob the shooter spares blocks the shot like an ally, so stray rounds don't hit it.
            if (ally.Owner == uid || !_mobState.IsAlive(ally.Owner, ally.Comp))
                continue;

            var surrendered = spare && TryComp<MobMoraleComponent>(ally.Owner, out var yielded)
                && yielded.State == MobMoraleState.Surrender;
            if (!surrendered && !IsAllyCached(uid, ally.Owner))
                continue;

            if (checkPassThrough && !surrendered)
            {
                var ev = new MobShotPassesAllyEvent(ally.Owner);
                RaiseLocalEvent(uid, ref ev);
                if (ev.Passes)
                    continue;
            }

            var position = _transform.GetMapCoordinates(ally.Owner).Position;
            var offset = position - from.Position;
            if (offset.LengthSquared() <= contact * contact || (position - to.Position).LengthSquared() <= melee * melee)
                return true;

            var along = Vector2.Dot(offset, direction);
            var velocity = lead > 0f && TryComp<PhysicsComponent>(ally.Owner, out var physics)
                ? physics.LinearVelocity
                : Vector2.Zero;
            var flight = bulletSpeed > 0f && along > 0f ? along / bulletSpeed : 0f;
            if (along > 0f && along <= length)
            {
                var across = MathF.Abs(offset.X * direction.Y - offset.Y * direction.X);
                if (across <= body + slope * along + velocity.Length() * (lead + flight) && !WallBefore(uid, from, offset))
                    return true;
            }

            if (velocity.LengthSquared() < MovingSpeed * MovingSpeed)
                continue;

            for (var step = 0; step <= LeadSteps; step++)
            {
                var ahead = offset + velocity * (flight + lead * step / LeadSteps);
                var aheadAlong = Vector2.Dot(ahead, direction);
                if (aheadAlong > 0f
                    && aheadAlong <= length
                    && MathF.Abs(ahead.X * direction.Y - ahead.Y * direction.X) <= body + slope * aheadAlong
                    && !WallBefore(uid, from, ahead))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether a wall blocks both edges of the line to the offset.</summary>
    private bool WallBefore(EntityUid uid, MapCoordinates from, Vector2 offset)
    {
        var distance = offset.Length();
        if (distance < 0.01f)
            return false;

        var side = new Vector2(-offset.Y, offset.X) / distance * WallEdge;
        return WallOnRay(uid, from, offset + side) && WallOnRay(uid, from, offset - side);
    }

    /// <summary>
    /// Whether something other than a creature or an active low cover piece blocks the ray. With a sense pass's ray
    /// budget spent it casts none and finds no wall, so the ally counts as exposed.
    /// </summary>
    private bool WallOnRay(EntityUid uid, MapCoordinates from, Vector2 offset)
    {
        if (_fireLineRays == 0)
            return false;

        if (_fireLineRays > 0)
            _fireLineRays--;

        _ai.Tally(NumobStat.Rays);
        var distance = offset.Length();
        var ray = new CollisionRay(from.Position, offset / distance, (int) CollisionGroup.BulletImpassable);
        foreach (var hit in _physics.IntersectRay(from.MapId, ray, distance, uid, false))
        {
            // A ship's shield only stops ship weapons.
            if (!HasComp<MobStateComponent>(hit.HitEntity)
                && !(TryComp<RequireProjectileTargetComponent>(hit.HitEntity, out var low) && low.Active)
                && !HasComp<ShipShieldComponent>(hit.HitEntity))
                return true;
        }

        return false;
    }

    /// <summary>Whether the ray hits a living ally before any wall.</summary>
    private bool AllyOnRay(EntityUid uid, MapId map, Vector2 origin, Vector2 direction, float length)
    {
        _ai.Tally(NumobStat.Rays);
        var ray = new CollisionRay(origin, direction, (int) CollisionGroup.BulletImpassable);
        // Nearest hit first.
        foreach (var hit in _physics.IntersectRay(map, ray, length, uid, false))
        {
            if (TryComp<RequireProjectileTargetComponent>(hit.HitEntity, out var low) && low.Active
                || HasComp<ShipShieldComponent>(hit.HitEntity))
                continue;

            if (!HasComp<MobStateComponent>(hit.HitEntity))
                return false;

            if (_mobState.IsAlive(hit.HitEntity) && IsAllyCached(uid, hit.HitEntity))
                return true;
        }

        return false;
    }

    /// <summary>Whether nothing occludes the line between the two points.</summary>
    public bool CanSee(MapCoordinates from, MapCoordinates to)
    {
        if (from.MapId != to.MapId)
            return false;

        var delta = to.Position - from.Position;
        var length = delta.Length();
        if (length < 0.0001f)
            return true;

        _ai.Tally(NumobStat.Rays);
        var reach = Math.Min(length, ExamineSystemShared.MaxRaycastRange);
        _occluder.IntersectRay(_wallHits, from.MapId, new Ray(from.Position, delta / length), reach);

        // An occluder standing on either end does not block, as in ExamineSystemShared.InRangeUnOccluded.
        foreach (var hit in _wallHits)
        {
            if (!TryComp<OccluderComponent>(hit.HitEntity, out var occluder))
                continue;

            var box = occluder.LocalBounds.Translated(_transform.GetWorldPosition(hit.HitEntity));
            if (!box.Contains(from.Position) && !box.Contains(to.Position))
                return false;
        }

        return true;
    }
}
