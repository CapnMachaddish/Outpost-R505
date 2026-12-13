using System.Numerics;
using Content.Server._Crescent.ShipShields;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Pyramid;
using Content.Shared._WG.ShipShields;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Pyramid;

/// <summary>
/// The Pyramid's usual attack, its flickering, and the alarm it raises in NPC crews. A swarm of antimatter missiles
/// leaves it one after another, fans out and curls in on the hull; a raised shield stops each at the cost of its heat,
/// and a hull is unmade where one lands, though nobody aboard is harmed by the blast itself.
/// </summary>
public sealed partial class WGPyramidSystem
{
    [Dependency] private ShipShieldsSystem _shields = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;

    private List<Entity<MapGridComponent>> _near = new();
    private readonly HashSet<EntityUid> _alarmed = new();

    #region Swarms

    /// <summary>Opens the rack: the swarm's missiles leave one after another from now on.</summary>
    public void StartSwarm(Entity<WGPyramidComponent> ent, EntityUid target, TimeSpan now)
    {
        if (!HasComp<MapGridComponent>(target))
            return;

        ent.Comp.NextBarrage = now + ent.Comp.BarrageEvery;
        ent.Comp.SwarmLeft = ent.Comp.SwarmCount;
        ent.Comp.SwarmTarget = target;
        ent.Comp.NextMissile = now;
        var line = Loc.GetString($"wg-pyramid-swarm-{_random.Next(1, SwarmLines + 1)}");
        foreach (var (_, mob) in Aboard(target))
            _popup.PopupEntity(line, mob, mob, PopupType.LargeCaution);

        PlayNear(Transform(ent), ent.Comp.Launch, 450f, ent.Comp.LaunchVolume);
    }

    /// <summary>Looses the next missile of the swarm once its moment comes.</summary>
    private void UpdateSwarm(Entity<WGPyramidComponent> ent, TransformComponent xform, TimeSpan now)
    {
        if (ent.Comp.SwarmLeft <= 0 || now < ent.Comp.NextMissile)
            return;

        if (ent.Comp.SwarmTarget is not { } target || TerminatingOrDeleted(target) || !TryComp<MapGridComponent>(target, out var grid)
            || Transform(target).MapID != xform.MapID)
        {
            ent.Comp.SwarmLeft = 0;
            return;
        }

        ent.Comp.SwarmLeft--;
        ent.Comp.NextMissile = now + TimeSpan.FromSeconds(ent.Comp.SwarmStep);

        // One brought in by hand attacks everything round it: some of the swarm goes for the other grids in range.
        var prey = new Entity<MapGridComponent>(target, grid);
        if (ent.Comp.Anywhere && _random.Prob(0.25f) && Bystander(ent, xform, target) is { } other)
            prey = other;

        var here = _transform.GetWorldPosition(xform);
        var toward = _transform.GetWorldPosition(prey) - here;
        var heading = toward.LengthSquared() > 0.01f ? Vector2.Normalize(toward) : Vector2.UnitY;
        var side = ent.Comp.SwarmLeft % 2 == 0 ? 1f : -1f;
        var leave = new Angle(side * _random.NextFloat(1.1f, 2.3f)).RotateVec(heading);

        var uid = Spawn(ent.Comp.Missile, new MapCoordinates(here + leave * _random.NextFloat(4f, 9f), xform.MapID));
        var missile = EnsureComp<WGPyramidMissileComponent>(uid);
        missile.Pyramid = ent;
        missile.Aim = AimPoint(prey);
        missile.Velocity = leave * ent.Comp.MissileSpeed;
        missile.Born = now;
        missile.Weave = _random.NextFloat(0f, MathF.Tau);
        missile.Speed = ent.Comp.MissileSpeed;
        missile.Turn = ent.Comp.MissileTurn;
        missile.Life = ent.Comp.MissileLife;
        missile.ShieldDamage = ent.Comp.MissileShieldDamage;
        missile.Explosion = ent.Comp.MissileExplosion;
        missile.Intensity = ent.Comp.MissileIntensity;
        missile.Slope = ent.Comp.MissileSlope;
        missile.MaxTile = ent.Comp.MissileMaxTile;
        missile.Drift = ent.Comp.RuptureDrift;
        missile.Reach = ent.Comp.RuptureReach;
        missile.Shear = ent.Comp.Shear;
    }

    /// <summary>Another grid within firing range of a summoned Pyramid, if any.</summary>
    private Entity<MapGridComponent>? Bystander(Entity<WGPyramidComponent> ent, TransformComponent xform, EntityUid target)
    {
        var here = _transform.GetWorldPosition(xform);
        var range = ent.Comp.FireRange;
        _near.Clear();
        _map.FindGridsIntersecting(xform.MapID, new Box2(here - new Vector2(range), here + new Vector2(range)), ref _near);
        _near.RemoveAll(grid => grid.Owner == target || ent.Comp.Spared.Contains(grid.Owner) || !InRange(grid, xform, range));
        return _near.Count > 0 ? _random.Pick(_near) : null;
    }

    /// <summary>A point of standing hull for a missile to fly at: a few tries at random, else the grid's middle.</summary>
    private EntityCoordinates AimPoint(Entity<MapGridComponent> grid)
    {
        var box = grid.Comp.LocalAABB;
        for (var i = 0; i < 8; i++)
        {
            var point = new Vector2(_random.NextFloat(box.Left, box.Right), _random.NextFloat(box.Bottom, box.Top));
            if (_map.TryGetTileRef(grid, grid.Comp, _map.LocalToTile(grid, grid.Comp, new EntityCoordinates(grid, point)), out var tile)
                && !tile.Tile.IsEmpty)
                return new EntityCoordinates(grid, point);
        }

        return new EntityCoordinates(grid, box.Center);
    }

    /// <summary>Flies every missile: it turns toward its point, weaving, and is spent on the first shield or hull it meets.</summary>
    private void UpdateMissiles(float frameTime, TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGPyramidMissileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var missile, out var xform))
        {
            if (xform.MapUid is not { } mapUid)
                continue;

            var position = _transform.GetWorldPosition(xform);
            var age = (float) (now - missile.Born).TotalSeconds;
            if (now - missile.Born >= missile.Life)
            {
                Unmake(uid, xform.MapID, position, WGPyramidRupture.Shield);
                continue;
            }

            var direction = missile.Velocity.LengthSquared() > 0.01f ? Vector2.Normalize(missile.Velocity) : Vector2.UnitY;
            if (missile.Aim.IsValid(EntityManager) && !TerminatingOrDeleted(missile.Aim.EntityId))
            {
                var aim = _transform.ToMapCoordinates(missile.Aim);
                var offset = aim.Position - position;
                var distance = offset.Length();
                if (aim.MapId == xform.MapID && distance > 0.5f)
                {
                    var wanted = offset / distance;
                    // It weaves on the way in and straightens for the last stretch.
                    var weave = MathF.Sin(age * 3.1f + missile.Weave) * 0.45f * Math.Clamp((distance - 12f) / 40f, 0f, 1f);
                    wanted = new Angle(weave).RotateVec(wanted);
                    // It fans out of the rack before it turns in earnest.
                    var turn = missile.Turn * Math.Clamp(age / 0.8f, 0.15f, 1f) * frameTime;
                    var between = (float) Angle.ShortestDistance(direction.ToAngle(), wanted.ToAngle()).Theta;
                    direction = new Angle(Math.Clamp(between, -turn, turn)).RotateVec(direction);
                }
            }

            missile.Velocity = direction * missile.Speed;
            // Two half steps a tick, so a thin wall or a shield's edge is not stepped over.
            var spent = false;
            for (var step = 0; step < 2 && !spent; step++)
            {
                position += missile.Velocity * frameTime * 0.5f;
                spent = Meet(uid, missile, xform.MapID, mapUid, position, now);
            }

            if (!spent)
                _transform.SetWorldPosition((uid, xform), position);
        }
    }

    /// <summary>Whether a missile at a point has met a shield that stops it or a hull, and was spent there.</summary>
    private bool Meet(EntityUid uid, WGPyramidMissileComponent missile, MapId map, EntityUid mapUid, Vector2 position, TimeSpan now)
    {
        _near.Clear();
        _map.FindGridsIntersecting(map, Box2.CenteredAround(position, new Vector2(26f)), ref _near, approx: true, includeMap: false);
        foreach (var grid in _near)
        {
            if (missile.Passed.Contains(grid) || missile.Spared.Contains(grid) || !TryComp<ShipShieldedComponent>(grid, out var shielded)
                || !TryComp<WGShipShieldVisualsComponent>(shielded.Shield, out var visuals))
                continue;

            var frame = visuals.Grid ?? shielded.Shield;
            if (TerminatingOrDeleted(frame)
                || !Inside(visuals.Contours, Vector2.Transform(position, _transform.GetInvWorldMatrix(frame))))
                continue;

            // A field that is down, spent or open on this side lets it through, once and for good.
            missile.Passed.Add(grid);
            if (_shields.AbsorbWolfgateCollision(grid, position, missile.ShieldDamage, 1f) >= missile.ShieldDamage)
                continue;

            Blame(missile, grid);
            if (missile.Shear != null)
            {
                _audio.PlayPvs(missile.Shear, new EntityCoordinates(mapUid, position),
                    AudioParams.Default.WithMaxDistance(140f).WithVolume(3f));
            }

            Unmake(uid, map, position, WGPyramidRupture.Shield);
            return true;
        }

        if (!_map.TryFindGridAt(new MapCoordinates(position, map), out var hullUid, out var hull) || missile.Spared.Contains(hullUid)
            || !_map.TryGetTileRef(hullUid, hull, _map.WorldToTile(hullUid, hull, position), out var tile) || tile.Tile.IsEmpty)
            return false;

        var at = new MapCoordinates(position, map);
        var source = missile.Pyramid is { } pyramid && !TerminatingOrDeleted(pyramid) ? pyramid : (EntityUid?) null;
        var blast = new WGPyramidMissileBlastEvent(at);
        RaiseLocalEvent(uid, ref blast);
        if (!blast.Cancelled)
            _explosion.QueueExplosion(at, missile.Explosion, missile.Intensity, missile.Slope, missile.MaxTile, source);
        Blame(missile, hullUid);
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } mob || !HasComp<MobStateComponent>(mob) || _mobState.IsDead(mob))
                continue;

            var mobXform = Transform(mob);
            if (mobXform.MapID != map || Vector2.Distance(_transform.GetWorldPosition(mobXform), position) > missile.Reach)
                continue;

            _drift.Add(mob, missile.Drift, WGDriftFlavour.Unmooring);
            _recoil.KickCamera(mob, _random.NextAngle().ToVec() * 1.6f);
        }

        Unmake(uid, map, position, WGPyramidRupture.Hull);
        if (source is { } owner && TryComp<WGPyramidComponent>(owner, out var comp) && comp.Collapsing == null)
        {
            var landed = comp.Landed.GetValueOrDefault(hullUid) + 1;
            comp.Landed[hullUid] = landed;
            if (hullUid == comp.Target && landed >= comp.BreakOffHits)
                BreakOff((owner, comp), Transform(owner), hullUid, now);
        }

        return true;
    }

    /// <summary>Tells the NPC crews of a ship a missile reached that the Pyramid has fired on them.</summary>
    private void Blame(WGPyramidMissileComponent missile, EntityUid grid)
    {
        if (missile.Pyramid is { } pyramid && !TerminatingOrDeleted(pyramid))
            _alerts.ReportPyramid(grid, pyramid);
    }

    /// <summary>Ends a missile in a rupture, unless whoever launched it draws its own end.</summary>
    private void Unmake(EntityUid uid, MapId map, Vector2 at, WGPyramidRupture kind)
    {
        var ended = new WGPyramidMissileEndedEvent(map, at, kind);
        RaiseLocalEvent(uid, ref ended);
        if (!ended.Handled)
            RaiseNetworkEvent(new WGPyramidRuptureEvent(map, at, kind), Filter.BroadcastMap(map));

        QueueDel(uid);
    }

    /// <summary>Whether a point lies inside a shield's outline, by crossings; nested contours leave holes.</summary>
    private static bool Inside(Vector2[][] contours, Vector2 point)
    {
        var inside = false;
        foreach (var contour in contours)
        {
            for (int i = 0, j = contour.Length - 1; i < contour.Length; j = i++)
            {
                var a = contour[i];
                var b = contour[j];
                if (a.Y > point.Y != b.Y > point.Y && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                    inside = !inside;
            }
        }

        return inside;
    }

    #endregion

    #region Flickering

    /// <summary>
    /// Now and then it stops being where it is and is somewhere else on its circle, sometimes twice in a breath. It
    /// holds still while a laser barrage charges, so the tethers keep their marks.
    /// </summary>
    private void UpdateFlicker(Entity<WGPyramidComponent> ent, TransformComponent xform, PhysicsComponent body, TimeSpan now)
    {
        if (now < ent.Comp.NextFlicker || ent.Comp.FireAt != null || ent.Comp.Volley.Count > 0)
            return;

        ent.Comp.NextFlicker = now + (_random.Prob(ent.Comp.FlickerAgain)
            ? TimeSpan.FromSeconds(_random.NextFloat(0.45f, 1f))
            : _random.Next(ent.Comp.FlickerMin, ent.Comp.FlickerMax));
        Flicker(ent, xform, body);
    }

    /// <summary>Moves it at once to a clear spot round its target, or a way off with none. False with nowhere clear.</summary>
    public bool Flicker(Entity<WGPyramidComponent> ent, TransformComponent xform, PhysicsComponent body)
    {
        var from = _transform.GetWorldPosition(xform);
        for (var i = 0; i < 8; i++)
        {
            Vector2 to;
            if (ent.Comp.Target is { } target && !TerminatingOrDeleted(target) && Transform(target).MapID == xform.MapID)
            {
                var centre = _transform.GetWorldPosition(target);
                var round = (from - centre).ToAngle() + (_random.Prob(0.5f) ? 1f : -1f) * _random.NextFloat(0.9f, MathF.PI);
                to = centre + round.ToVec() * ent.Comp.StandOff * _random.NextFloat(0.85f, 1.35f);
            }
            else
            {
                to = from + _random.NextAngle().ToVec() * ent.Comp.FlickerRoam * _random.NextFloat(0.5f, 1f);
            }

            // Never into a hull, or so near one that its bubble would throw the ship.
            _near.Clear();
            _map.FindGridsIntersecting(xform.MapID, Box2.CenteredAround(to, new Vector2(ent.Comp.BubbleRadius * 2f)), ref _near,
                approx: true, includeMap: false);
            if (_near.Count > 0)
                continue;

            _transform.SetWorldPosition((ent, xform), to);
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
            ent.Comp.Orbit = _random.Prob(0.5f) ? 1f : -1f;
            RaiseNetworkEvent(new WGPyramidFlickerEvent(GetNetEntity(ent), xform.MapID, from, to), Filter.BroadcastMap(xform.MapID));
            PlayNear(xform, ent.Comp.Flicker, 420f, 3f);
            return true;
        }

        return false;
    }

    #endregion

    #region NPC crews

    /// <summary>
    /// Every NPC-crewed ship within its alarm range takes it for a vessel that has fired on them: their captains turn
    /// to fight and their gunners lay on it, though it is no grid and its fire names no attacking ship.
    /// </summary>
    private void AlarmCrews(Entity<WGPyramidComponent> ent, TransformComponent xform)
    {
        _alarmed.Clear();
        var crews = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crews.MoveNext(out _, out _, out var crewXform))
        {
            if (crewXform.GridUid is { } grid && crewXform.MapID == xform.MapID)
                _alarmed.Add(grid);
        }

        // Reported after the walk: an alert changes the crews' components.
        foreach (var grid in _alarmed)
        {
            if (!TerminatingOrDeleted(grid) && InRange(grid, xform, ent.Comp.AlarmRange))
                _alerts.ReportPyramid(grid, ent);
        }
    }

    #endregion
}
