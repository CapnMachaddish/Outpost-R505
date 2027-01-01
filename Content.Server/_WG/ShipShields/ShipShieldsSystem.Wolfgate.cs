using System.Numerics;
using Content.Server._WG.ShipShields;
using System.Linq;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.ShipShields;
using Content.Shared.Physics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Content.Shared.Projectiles;
using Content.Shared._Mono.Weapons.Ranged.Components;

namespace Content.Server._Crescent.ShipShields;

public sealed partial class ShipShieldsSystem
{
    // The surface covers one tick of travel below the default projectile raycast cutoff.
    private const float ShieldSurfaceRadius = 0.65f;

    /// <summary>How far, in metres, a shield may trail its ship before it is moved.</summary>
    private const float ShieldFollowSlack = 0.01f;

    /// <summary>How far a shield may trail its ship's turn before it is moved: about 1 cm at a 100 m hull edge.</summary>
    private const double ShieldFollowSlackRadians = 0.0001;

    [Dependency] private SharedMapSystem _wgShieldMap = default!;
    [Dependency] private IConfigurationManager _wgShieldCfg = default!;

    /// <summary>Fat-box margin for shield edges in the broadphase tree (<c>wg.shields.proxy_margin</c>).</summary>
    private float _wgShieldProxyMargin;
    private readonly HashSet<EntityUid> _wgChangedShieldHulls = new();
    private float _wgHullAccumulator;

    /// <summary>Tracks hull changes without rebuilding every projectile tick.</summary>
    private void InitializeWolfgateShields()
    {
        SubscribeLocalEvent<TileChangedEvent>(OnWolfgateShieldTileChanged);
        SubscribeLocalEvent<ShipShieldComponent, ProjectileReflectAttemptEvent>(OnWolfgateShieldContact);
        SubscribeLocalEvent<ShipShieldComponent, WGShipShieldProjectileRayHitEvent>(OnWolfgateShieldRayHit);
        SubscribeLocalEvent<ShipShieldedComponent, MoveEvent>(OnWolfgateShieldGridMove);
        SubscribeLocalEvent<ShipShieldedComponent, EntityTerminatingEvent>(OnWolfgateShieldGridTerminating);
        InitializeWolfgateDeflectors();
        InitializeWolfgateShieldCosts();
        Subs.CVar(_wgShieldCfg, WGShipShieldCVars.ProxyMargin, SetWolfgateShieldProxyMargins, true);
    }

    /// <summary>
    /// Shield edges keep a fat box in the broadphase tree, so a shield following its hull is reinserted only once it
    /// leaves the box. Safe because the edges have an empty mask: only moving rounds pair with them, and those search
    /// the tree on their own moves. Rays still test the exact boxes.
    /// </summary>
    private void SetWolfgateShieldProxyMargins(float margin)
    {
        _wgShieldProxyMargin = margin;
        var query = EntityQueryEnumerator<ShipShieldComponent>();
        while (query.MoveNext(out var shield, out _))
            _wgShieldAudioLookup.SetProxyMargin(shield, margin);
    }

    private void OnWolfgateShieldGridMove(EntityUid uid, ShipShieldedComponent component, ref MoveEvent args)
    {
        FollowWolfgateShieldGrid(component.Shield, uid, args.Component);
    }

    private void OnWolfgateShieldGridTerminating(EntityUid uid, ShipShieldedComponent component, ref EntityTerminatingEvent args)
    {
        _wgChangedShieldHulls.Remove(uid);
        TryQueueDel(component.Shield);
    }
    private void OnWolfgateShieldTileChanged(ref TileChangedEvent args)
    {
        if (!args.Changes.Any(c => c.OldTile.IsEmpty != c.NewTile.IsEmpty))
            return;
        if (HasComp<ShipShieldedComponent>(args.Entity))
            _wgChangedShieldHulls.Add(args.Entity);
        // A hull's own heat capacity follows its size.
        if (TryComp<WGShipHeatComponent>(args.Entity, out var hull))
            hull.Sized = false;
    }

    /// <summary>Refreshes changing hulls and emitter health.</summary>
    private void UpdateWolfgateShields(float frameTime)
    {
        UpdateWolfgateFtlShields();
        UpdateWolfgateShieldTails();
        UpdateWolfgateShieldPvs(frameTime);
        UpdateWolfgateHullHeat(frameTime);
        UpdateWolfgateVents();
        UpdateWolfgateRadarMarks(frameTime);
        var query = EntityQueryEnumerator<WGShipShieldVisualsComponent, ShipShieldComponent>();
        while (query.MoveNext(out var uid, out var visuals, out var shield))
            UpdateWolfgateShieldHealth(uid, visuals, shield.Source);

        _wgHullAccumulator += frameTime;
        if (_wgHullAccumulator < 0.5f)
            return;
        _wgHullAccumulator = 0f;
        UpdateWolfgateUnarmedShields();
        foreach (var grid in _wgChangedShieldHulls)
        {
            if (TryComp<ShipShieldedComponent>(grid, out var shielded) &&
                TryComp<MapGridComponent>(grid, out var mapGrid) &&
                TryComp<PhysicsComponent>(shielded.Shield, out var physics))
                CreateWolfgateShieldHull(shielded.Shield, grid, mapGrid, physics);
        }
        _wgChangedShieldHulls.Clear();
    }

    /// <summary>Keeps the perimeter in the map broadphase beyond the grid tile bounds.</summary>
    private void FollowWolfgateShieldGrid(EntityUid shield, EntityUid grid, TransformComponent? gridTransform = null)
    {
        if (TerminatingOrDeleted(shield) || TerminatingOrDeleted(grid) || !Resolve(grid, ref gridTransform, false))
            return;
        var shieldTransform = Transform(shield);
        if (gridTransform.MapUid is not { } map || gridTransform.MapID == MapId.Nullspace)
        {
            if (shieldTransform.ParentUid.IsValid())
                _transformSystem.DetachEntity(shield, shieldTransform);
            return;
        }
        // Runs on every move of a moving hull, so a grid on its map reads its local pose instead of walking matrices.
        Vector2 position;
        Angle rotation;
        if (gridTransform.ParentUid == map)
        {
            position = gridTransform.LocalPosition;
            rotation = gridTransform.LocalRotation;
        }
        else
        {
            var origin = _transformSystem.ToMapCoordinates(new EntityCoordinates(grid, Vector2.Zero));
            position = Vector2.Transform(origin.Position, _transformSystem.GetInvWorldMatrix(map));
            rotation = _transformSystem.GetWorldRotation(gridTransform) - _transformSystem.GetWorldRotation(map);
        }
        // Moving the shield reinserts every perimeter fixture; a drift this small isn't worth it, and the gap never grows past it.
        if (shieldTransform.ParentUid == map &&
            (shieldTransform.LocalPosition - position).LengthSquared() < ShieldFollowSlack * ShieldFollowSlack &&
            Math.Abs(Angle.ShortestDistance(shieldTransform.LocalRotation, rotation).Theta) < ShieldFollowSlackRadians)
            return;
        // One call, so a ship's move costs the shield one move event and one lookup update rather than two.
        _transformSystem.SetCoordinates(shield, shieldTransform, new EntityCoordinates(map, position), rotation);
    }

    /// <summary>Passes shots from the protected ship, other protected autonomous fire and rounds a deflector already slowed.</summary>
    private bool IsWolfgateShieldFriendlyProjectile(EntityUid shield, EntityUid projectile)
    {
        if (!TryComp<ShipShieldComponent>(shield, out var shieldComp))
            return false;
        if (HasWolfgateDeflectorPassed(shield, projectile))
            return true;
        if (TryComp<ProjectileGridPhaseComponent>(projectile, out var phase) && phase.SourceGrid == shieldComp.Shielded)
            return true;
        if (!_shipWeaponProjectileQuery.HasComponent(projectile) || !_projectileQuery.TryGetComponent(projectile, out var shot))
            return false;
        var attempt = new WGShipShieldInterceptAttemptEvent(shieldComp.Shielded, projectile, shot.Weapon, shot.Shooter);
        RaiseLocalEvent(ref attempt);
        return attempt.Cancelled;
    }
    /// <summary>Uses the padded hull perimeter for both collisions and rendering.</summary>
    private void CreateWolfgateShieldHull(EntityUid shield, EntityUid grid, MapGridComponent mapGrid, PhysicsComponent physics, Vector2[][]? existingContours = null)
    {
        FollowWolfgateShieldGrid(shield, grid);
        var visuals = EnsureComp<WGShipShieldVisualsComponent>(shield);
        var contours = existingContours ?? WGShipShieldGeometry.CreateContours(_wgShieldMap.GetAllTiles(grid, mapGrid).Select(t => t.GridIndices), mapGrid.TileSize);
        // A tile loss inside the same bounding fit leaves the perimeter unchanged: keep the fixtures and skip the resend.
        if (existingContours == null && TryComp<WGShipShieldShuntComponent>(shield, out var previous) &&
            previous.Center == mapGrid.LocalAABB.Center && ContoursMatch(visuals.Contours, contours) &&
            TryComp<FixturesComponent>(shield, out var current) &&
            current.Fixtures.Keys.Any(n => n.StartsWith("wgShield", StringComparison.Ordinal)))
            return;
        if (TryComp<FixturesComponent>(shield, out var fixtures))
        {
            foreach (var name in fixtures.Fixtures.Keys.Where(n => n.StartsWith("wgShield", StringComparison.Ordinal)).ToArray())
                _fixtureSystem.DestroyFixture(shield, name, updates: false, body: physics);
        }
        var allocation = SyncWolfgateShieldShunt(shield, grid, mapGrid);
        var index = 0;
        foreach (var contour in contours)
        for (var i = 0; i < contour.Length; i++)
        {
            var start = contour[i];
            var end = contour[(i + 1) % contour.Length];
            foreach (var segment in WGShipShieldShuntMath.ProtectedSegments(start, end, allocation.Center,
                         allocation.DirectionRadians, allocation.Concentration, allocation.ArcRadians))
            {
                var edge = new EdgeShape();
                edge.SetOneSided(contour[(i + contour.Length - 1) % contour.Length], segment.Start,
                    segment.End, contour[(i + 2) % contour.Length]);
                var name = $"wgShield{index++}";
                _fixtureSystem.TryCreateFixture(shield, edge, name, hard: true,
                    collisionLayer: (int) CollisionGroup.BulletImpassable, updates: false, body: physics);
                if (_fixtureSystem.GetFixtureOrNull(shield, name) is { } fixture)
                    _physicsSystem.SetRadius(shield, name, fixture, edge, ShieldSurfaceRadius * mapGrid.TileSize, body: physics);
            }
        }
        // Removing the last fixture normally disables collision; restore it after the whole rebuild.
        _fixtureSystem.FixtureUpdate(shield, body: physics);
        _physicsSystem.SetCanCollide(shield, index > 0, body: physics);
        _physicsSystem.WakeBody(shield, body: physics);
        _wgShieldAudioLookup.SetProxyMargin(shield, _wgShieldProxyMargin);
        visuals.Grid = grid;
        visuals.Contours = contours;
        UpdateWolfgateShieldHealth(shield, visuals, Comp<ShipShieldComponent>(shield).Source);
        if (existingContours == null)
        {
            DirtyFields(shield, visuals, null,
                nameof(WGShipShieldVisualsComponent.Contours),
                nameof(WGShipShieldVisualsComponent.Grid),
                nameof(WGShipShieldVisualsComponent.Health));
        }
    }

    /// <summary>Compares contour sets vertex by vertex within a small tolerance.</summary>
    private static bool ContoursMatch(Vector2[][] a, Vector2[][] b)
    {
        if (a.Length != b.Length)
            return false;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i].Length != b[i].Length)
                return false;
            for (var j = 0; j < a[i].Length; j++)
            {
                if (Math.Abs(a[i][j].X - b[i][j].X) > 1e-3f || Math.Abs(a[i][j].Y - b[i][j].Y) > 1e-3f)
                    return false;
            }
        }
        return true;
    }

    private void UpdateWolfgateShieldHealth(EntityUid uid, WGShipShieldVisualsComponent visuals, EntityUid? source)
    {
        var health = source is { } emitterUid && TryComp<ShipShieldEmitterComponent>(emitterUid, out var emitter)
            ? GetWolfgateShieldHealth(emitter) : 1f;
        if (Math.Abs(visuals.Health - health) < 0.001f)
            return;
        visuals.Health = health;
        DirtyField(uid, visuals, nameof(WGShipShieldVisualsComponent.Health));
    }

    /// <summary>Returns remaining capacity against damage and additional power limits.</summary>
    public static float GetWolfgateShieldHealth(ShipShieldEmitterComponent emitter)
    {
        var damageFraction = emitter.Damage / Math.Max(emitter.DamageLimit, 1f);
        var loadFraction = CalculateLoadDamage(emitter) / Math.Max(emitter.MaxDraw, 1f);
        return Math.Clamp(1f - Math.Max(damageFraction, loadFraction), 0f, 1f);
    }

    /// <summary>Consumes a confirmed ray hit before its one-sided edge can miss physical contact.</summary>
    private void OnWolfgateShieldRayHit(EntityUid uid, ShipShieldComponent component, ref WGShipShieldProjectileRayHitEvent args)
    {
        if (IsWolfgateShieldFriendlyProjectile(uid, args.Projectile) ||
            !_shipWeaponProjectileQuery.HasComponent(args.Projectile) || args.Component.ProjectileSpent)
            return;
        _transformSystem.SetCoordinates(args.Projectile, _transformSystem.ToCoordinates(args.Position));
        var contact = new ProjectileReflectAttemptEvent(args.Projectile, args.Component, false);
        OnWolfgateShieldContact(uid, component, ref contact);
        args.Handled = args.Component.ProjectileSpent || HasWolfgateDeflectorPassed(uid, args.Projectile);
    }

    /// <summary>Consumes ship weapon projectiles after a real shield contact.</summary>
    private void OnWolfgateShieldContact(EntityUid uid, ShipShieldComponent component, ref ProjectileReflectAttemptEvent args)
    {
        if (IsWolfgateShieldFriendlyProjectile(uid, args.ProjUid) || !_shipWeaponProjectileQuery.HasComponent(args.ProjUid) ||
            !_projectileQuery.TryGetComponent(args.ProjUid, out var projectile) || projectile.ProjectileSpent)
            return;
        args.Cancelled = true;
        var strength = WolfgateShieldStrength(uid, args.ProjUid);
        if (strength <= 0f)
            return;
        if (component.Source is { } deflector && TryDeflectWolfgateProjectile(uid, component, deflector, args.ProjUid, projectile, strength))
            return;
        DisarmWolfgateAbsorbedProjectile(args.ProjUid);
        var impactPosition = WolfgateShieldImpactPosition(uid, args.ProjUid);
        var launchGrid = CompOrNull<ProjectileGridPhaseComponent>(args.ProjUid)?.SourceGrid;
        if (component.Source is { } source)
        {
            var emitter = Comp<ShipShieldEmitterComponent>(source);
            var previousDamage = emitter.Damage;
            var ev = new ShieldDeflectedEvent(args.ProjUid, projectile);
            RaiseLocalEvent(source, ref ev);
            var hit = emitter.Damage - previousDamage;
            var absorbed = hit / strength;
            // The generator is charged its share of the hit; the hull's own capacity takes the rest.
            emitter.Damage = previousDamage + WolfgateHitCharge(source, emitter, absorbed, hit);
            ReportWolfgateShieldAttack(component, absorbed, launchGrid, projectile.Weapon, projectile.Shooter);
            var impactStrength = WGShipShieldEffects.ImpactStrength(emitter.Damage - previousDamage,
                WGShipShieldEffects.EffectiveCapacity(emitter.DamageLimit, emitter.MaxDraw, emitter.PowerModifier, emitter.DamageExp));
            WolfgateShieldImpact(uid, impactPosition, impactStrength);
        }
        else
        {
            WolfgateShieldImpact(uid, impactPosition, projectile.Damage.GetTotal() > 0 ? 1f : 0f);
            projectile.ProjectileSpent = true;
            QueueDel(args.ProjUid);
            ReportWolfgateShieldAttack(component, (float) projectile.Damage.GetTotal(), launchGrid, projectile.Weapon, projectile.Shooter);
        }
    }
    /// <summary>Captures the contact before projectile triggers can remove it.</summary>
    private Vector2 WolfgateShieldImpactPosition(EntityUid shield, EntityUid projectile)
    {
        var local = Vector2.Transform(_transformSystem.GetWorldPosition(projectile), _transformSystem.GetInvWorldMatrix(shield));
        return TryComp<WGShipShieldVisualsComponent>(shield, out var visuals)
            ? WGShipShieldGeometry.ClosestPoint(visuals.Contours, local)
            : local;
    }

    /// <summary>Reports a damage-scaled impact on the visible perimeter.</summary>
    private void WolfgateShieldImpact(EntityUid shield, Vector2 position, float strength)
    {
        if (strength <= 0f || !HasComp<WGShipShieldVisualsComponent>(shield))
            return;
        PlayWolfgateShieldImpact(shield, position);
        // Shield entities are visible on their whole map, including edges outside their origin's PVS.
        RaiseNetworkEvent(new WGShipShieldImpactEvent(GetNetEntity(shield), position, strength), Filter.BroadcastMap(Transform(shield).MapID));
    }
}
