using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Destructible;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Atmos;
using Content.Shared._Crescent.ShipShields;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Finds windows that would vent a room into vacuum if broken, so caring mobs leave them alone.</summary>
public sealed partial class MobWindowCareSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobMoraleSystem _morale = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly Vector2i[] Sides = { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right };

    private readonly HashSet<Entity<AirtightComponent>> _nearby = new();

    /// <summary>
    /// Whether the mob minds venting windows right now: it has window care, isn't under attack and doesn't stand in
    /// vacuum already.
    /// </summary>
    public bool Cares(EntityUid uid, MobWindowCareComponent? care = null)
    {
        if (!Resolve(uid, ref care, false) || !Minds(uid, care))
            return false;

        return _morale.GetSuppression(uid) <= care.Suppression
            && !(TryComp<MobSensesComponent>(uid, out var senses) && _timing.CurTime < senses.ThreatUntil);
    }

    /// <summary>Whether a caring mob leaves the obstacle whole, marking its hostile unreachable for a while.</summary>
    public bool SparesObstacle(EntityUid uid, EntityUid obstacle)
    {
        if (!TryComp<MobWindowCareComponent>(uid, out var care)
            || !Minds(uid, care)
            || !IsVentingWindow(obstacle))
            return false;

        if (TryComp<MobSensesComponent>(uid, out var senses) && senses.Hostile is { } hostile)
            _senses.MarkNoPath(senses, hostile, senses.HostilePosition);

        return true;
    }

    /// <summary>Whether the care is on and the mob doesn't stand in vacuum it ignores.</summary>
    private bool Minds(EntityUid uid, MobWindowCareComponent care)
    {
        return care.Enabled && (care.CaresInVacuum || !InVacuum(uid));
    }

    /// <summary>Whether a caring mob would have to smash a venting window to follow the path.</summary>
    public bool PathBreaksVentingWindow(EntityUid uid, PathResultEvent path)
    {
        if (!TryComp<MobWindowCareComponent>(uid, out var care) || !care.Enabled)
            return false;

        foreach (var node in path.Path)
        {
            if (node.Data.IsFreeSpace || !TryComp<MapGridComponent>(node.GraphUid, out var grid))
                continue;

            var tile = _map.LocalToTile(node.GraphUid, grid, node.Coordinates);
            var anchored = _map.GetAnchoredEntitiesEnumerator(node.GraphUid, grid, tile);
            while (anchored.MoveNext(out var ent))
            {
                if (IsVentingWindow(ent.Value))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether a shot along the line, or its spread, would hit a venting window before any wall.</summary>
    public bool VentingWindowOnLine(EntityUid uid, MapCoordinates from, MapCoordinates to, float cone,
        MobWindowCareComponent? care = null)
    {
        if (!Resolve(uid, ref care, false) || from.MapId != to.MapId)
            return false;

        var delta = to.Position - from.Position;
        var length = delta.Length();
        if (length < 0.01f)
            return false;

        var direction = delta / length;
        length += care.Overshoot;
        var edge = MathHelper.DegreesToRadians(cone);
        return VentingOnRay(uid, from.MapId, from.Position, direction, length)
            || edge > 0.001f
            && (VentingOnRay(uid, from.MapId, from.Position, RotateBy(direction, edge), length)
                || VentingOnRay(uid, from.MapId, from.Position, RotateBy(direction, -edge), length));
    }

    /// <summary>Whether a thrown item would hit a venting window, or land close enough to break one.</summary>
    public bool VentingWindowNearThrow(EntityUid uid, MapCoordinates from, MapCoordinates to,
        MobWindowCareComponent? care = null)
    {
        if (!Resolve(uid, ref care, false) || from.MapId != to.MapId)
            return false;

        var delta = to.Position - from.Position;
        var length = delta.Length();
        var landing = to.Position;
        if (length > 0.01f)
        {
            var ray = new CollisionRay(from.Position, delta / length, (int) CollisionGroup.ItemMask);
            // Nearest hit first.
            foreach (var hit in _physics.IntersectRay(from.MapId, ray, length, uid, false))
            {
                if (HasComp<MobStateComponent>(hit.HitEntity))
                    continue;

                if (IsVentingWindow(hit.HitEntity))
                    return true;

                landing = hit.HitPos;
                break;
            }
        }

        _nearby.Clear();
        _lookup.GetEntitiesInRange(new MapCoordinates(landing, from.MapId), care.BlastRadius, _nearby,
            LookupFlags.Static);
        foreach (var window in _nearby)
        {
            if (IsVentingWindow(window))
                return true;
        }

        return false;
    }

    /// <summary>Whether the ray hits a venting window first. Creatures and low cover don't stop the ray.</summary>
    private bool VentingOnRay(EntityUid uid, MapId map, Vector2 origin, Vector2 direction, float length)
    {
        var ray = new CollisionRay(origin, direction, (int) CollisionGroup.BulletImpassable);
        // Nearest hit first.
        foreach (var hit in _physics.IntersectRay(map, ray, length, uid, false))
        {
            if (HasComp<MobStateComponent>(hit.HitEntity)
                || TryComp<RequireProjectileTargetComponent>(hit.HitEntity, out var low) && low.Active
                || HasComp<ShipShieldComponent>(hit.HitEntity))
                continue;

            return IsVentingWindow(hit.HitEntity);
        }

        return false;
    }

    /// <summary>Whether the mob stands off any grid or on a tile with near vacuum.</summary>
    private bool InVacuum(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid)
            return true;

        var tile = _transform.GetGridTilePositionOrDefault((uid, xform));
        return _atmos.GetTileMixture(grid, xform.MapUid, tile) is not { } mixture
            || mixture.Pressure < Atmospherics.HazardLowPressure;
    }

    /// <summary>Whether the entity is breakable airtight glass with air on one side and vacuum on another.</summary>
    public bool IsVentingWindow(EntityUid uid)
    {
        if (!TryComp<AirtightComponent>(uid, out var airtight)
            || !airtight.AirBlocked
            || !HasComp<DestructibleComponent>(uid)
            // Walls and doors occlude; so does tinted glass, which still vents.
            || HasComp<OccluderComponent>(uid) && !_tag.HasTag(uid, WindowTag))
            return false;

        var xform = Transform(uid);
        if (xform.GridUid is not { } grid)
            return false;

        var tile = _transform.GetGridTilePositionOrDefault((uid, xform));
        var aired = false;
        var vacuum = false;
        Sample(grid, xform.MapUid, tile, ref aired, ref vacuum);
        foreach (var side in Sides)
        {
            Sample(grid, xform.MapUid, tile + side, ref aired, ref vacuum);
        }

        return aired && vacuum;
    }

    /// <summary>Notes whether the tile holds breathable air or near vacuum. Walls hold no air.</summary>
    private void Sample(EntityUid grid, EntityUid? map, Vector2i tile, ref bool aired, ref bool vacuum)
    {
        if (_atmos.GetTileMixture(grid, map, tile) is not { } mixture)
            return;

        var pressure = mixture.Pressure;
        if (pressure >= Atmospherics.WarningLowPressure)
            aired = true;
        else if (pressure < Atmospherics.HazardLowPressure)
            vacuum = true;
    }

    private static Vector2 RotateBy(Vector2 direction, float radians)
    {
        var (sin, cos) = MathF.SinCos(radians);
        return new Vector2(direction.X * cos - direction.Y * sin, direction.X * sin + direction.Y * cos);
    }
}
