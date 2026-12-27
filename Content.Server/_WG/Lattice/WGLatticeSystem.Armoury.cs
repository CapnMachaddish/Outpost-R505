using System.Linq;
using System.Numerics;
using Content.Server._Crescent.ShipShields;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Remade.Monolith;
using Content.Server._WG.Remade.Ward;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.Lattice;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Lattice;

/// <summary>An anchor station's heavier defences, all worked from its current target.</summary>
public sealed partial class WGLatticeSystem
{
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private ShipShieldsSystem _shields = default!;
    [Dependency] private WGCrewAlertSystem _crewAlerts = default!;
    [Dependency] private WGDriftMindSystem _driftMind = default!;

    private static readonly EntProtoId MarkProto = "WGLatticeMark";

    /// <summary>How long a neighbour keeps firing on a target after the station fighting it last asked.</summary>
    private static readonly TimeSpan AssistHold = TimeSpan.FromSeconds(2);

    /// <summary>Seconds between an anchor's calls to the NPC crews round it.</summary>
    private static readonly TimeSpan RallyEvery = TimeSpan.FromSeconds(2);

    private readonly Dictionary<EntityUid, TimeSpan> _nextRally = new();
    private readonly List<LatticeWave> _latticeWaves = new();
    private readonly HashSet<EntityUid> _rallied = new();

    /// <summary>A reality wave in flight, and the ships and people it has passed.</summary>
    private sealed record LatticeWave(EntityUid Station, MapId Map, Vector2 Origin, TimeSpan Left, float Speed, float Reach)
    {
        public readonly HashSet<EntityUid> Reached = new();
        public readonly HashSet<EntityUid> Heard = new();
    }

    /// <summary>One defence pass of a station's heavier defences.</summary>
    private void UpdateArmoury(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform,
        WGLatticeProfilePrototype profile, bool ownFight, TimeSpan now)
    {
        var armoury = profile.Armoury;
        Stillness(station, comp, xform, armoury);
        UpdateStrikes(station, comp, xform, armoury, now);
        UpdateHymn(station, comp, xform, profile, now);
        UpdateSwarm(station, comp, xform, armoury, now);
        if (comp.Target is not { } target)
            return;

        if (armoury.Sympathy && ownFight)
            Rouse(station, comp, xform, target, now);

        if (now >= comp.NextStrike && comp.StrikeAt == null)
            PaintStrike(station, comp, xform, armoury, target, now);

        if (now >= comp.NextSwarm && comp.SwarmLeft == 0 && ShieldRaised(target))
            StartSwarm(station, comp, xform, armoury, target, now);

        if (now >= comp.NextWave)
        {
            comp.NextWave = now + TimeSpan.FromSeconds(armoury.WaveEvery);
            SendWave(station, xform, armoury, now);
        }

        if (!_nextRally.TryGetValue(station, out var rally) || now >= rally)
        {
            _nextRally[station] = now + RallyEvery;
            Rally(station, comp, xform, armoury, target);
        }
    }

    #region Stillness

    /// <summary>Slows every ship the station fights, and any crewed Monolith carrier, within its stillness range.</summary>
    private void Stillness(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform, WGLatticeArmoury armoury)
    {
        var from = _transform.GetWorldPosition(xform);
        var keep = MathF.Pow(Math.Clamp(armoury.StillnessKeep, 0f, 1f), DefenceInterval);
        foreach (var ship in Foes(comp))
        {
            if (!TryComp<PhysicsComponent>(ship, out var body) || TerminatingOrDeleted(ship))
                continue;

            var shipXform = Transform(ship);
            if (shipXform.MapUid != xform.MapUid
                || Vector2.Distance(from, _transform.GetWorldPosition(shipXform)) > armoury.StillnessRange)
                continue;

            var speed = body.LinearVelocity.Length();
            if (speed <= armoury.StillnessSpeed)
                continue;

            var slowed = armoury.StillnessSpeed + (speed - armoury.StillnessSpeed) * keep;
            _physics.SetLinearVelocity(ship, body.LinearVelocity * (slowed / speed), body: body);
        }
    }

    /// <summary>A station's foes: its target, its attackers and any crewed Monolith carrier.</summary>
    private IEnumerable<EntityUid> Foes(WGLatticeAnchorStationComponent comp)
    {
        if (comp.Target is { } target)
            yield return target;

        foreach (var enemy in comp.Hostiles.Keys)
        {
            if (enemy != comp.Target && HasComp<MapGridComponent>(enemy))
                yield return enemy;
        }

        foreach (var ship in _scionShips)
        {
            if (ship != comp.Target && !comp.Hostiles.ContainsKey(ship) && ScionCrewed(ship))
                yield return ship;
        }
    }

    #endregion

    #region Sympathy

    /// <summary>Asks the station's two neighbours on the ring to fire on its target too.</summary>
    private void Rouse(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform, EntityUid target, TimeSpan now)
    {
        if (xform.MapUid is not { } map || !LoadHex(map) || !_hex.TryGetValue(map, out var ring))
            return;

        var index = ring.FindIndex(anchor => anchor.Core == comp.Core);
        if (index < 0)
            return;

        foreach (var step in new[] { -1, 1 })
        {
            var core = ring[(index + step + ring.Count) % ring.Count].Core;
            if (!Holds(core) || Transform(core).GridUid is not { } neighbour || neighbour == station
                || !TryComp<WGLatticeAnchorStationComponent>(neighbour, out var other))
                continue;

            other.Assist = target;
            other.AssistUntil = now + AssistHold;
        }
    }

    #endregion

    #region Waves

    /// <summary>Sends a reality wave out from the station.</summary>
    private void SendWave(EntityUid station, TransformComponent xform, WGLatticeArmoury armoury, TimeSpan now)
    {
        var at = _transform.GetMapCoordinates(xform);
        _latticeWaves.Add(new LatticeWave(station, at.MapId, at.Position, now, armoury.WaveSpeed, armoury.WaveReach));
        RaiseNetworkEvent(new WGLatticeWaveEvent(at.MapId, at.Position, armoury.WaveSpeed, armoury.WaveReach), Filter.BroadcastMap(at.MapId));
    }

    /// <summary>Touches each hostile ship a wave's front has reached since the last pass; a disarmed map's waves are dropped.</summary>
    private void UpdateWaves(TimeSpan now)
    {
        for (var i = _latticeWaves.Count - 1; i >= 0; i--)
        {
            var wave = _latticeWaves[i];
            if (!_maps.TryGetMap(wave.Map, out var map) || Disarmed(map))
            {
                _latticeWaves.RemoveAt(i);
                continue;
            }

            var front = (float) (now - wave.Left).TotalSeconds * wave.Speed;
            if (TryComp<WGLatticeAnchorStationComponent>(wave.Station, out var comp) && TryGetProfile(wave.Station, out var profile))
            {
                foreach (var ship in Foes(comp))
                {
                    if (wave.Reached.Contains(ship) || TerminatingOrDeleted(ship))
                        continue;

                    var shipXform = Transform(ship);
                    if (shipXform.MapID != wave.Map)
                        continue;

                    var distance = Vector2.Distance(_transform.GetWorldPosition(shipXform), wave.Origin);
                    if (distance > front || distance > wave.Reach)
                        continue;

                    wave.Reached.Add(ship);
                    Lurch(ship, profile.Armoury);
                }

                foreach (var session in _player.Sessions)
                {
                    if (session.AttachedEntity is not { } mob || wave.Heard.Contains(mob))
                        continue;

                    var at = _transform.GetMapCoordinates(mob);
                    if (at.MapId != wave.Map)
                        continue;

                    var distance = Vector2.Distance(at.Position, wave.Origin);
                    if (distance > front || distance > wave.Reach)
                        continue;

                    wave.Heard.Add(mob);
                    _audio.PlayGlobal(profile.Armoury.Wave, session, AudioParams.Default.WithVolume(5f - 14f * distance / wave.Reach));
                }
            }

            if (front > wave.Reach)
                _latticeWaves.RemoveAt(i);
        }
    }

    /// <summary>A wave passing through a hostile ship: it slows, and those aboard take Drift. The client jolts their view.</summary>
    private void Lurch(EntityUid ship, WGLatticeArmoury armoury)
    {
        if (TryComp<PhysicsComponent>(ship, out var body))
            _physics.SetLinearVelocity(ship, body.LinearVelocity * Math.Clamp(armoury.WaveStutter, 0f, 1f), body: body);

        foreach (var mob in Aboard(ship))
            _driftMind.Add(mob, armoury.WaveDrift, WGDriftFlavour.Unmooring);
    }

    #endregion

    #region Rally

    /// <summary>
    /// Tells NPC crews in reach that the station's target is a threat. A ship on the target's side, or one that is
    /// itself fighting the station, doesn't answer.
    /// </summary>
    public void Rally(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform, WGLatticeArmoury armoury,
        EntityUid target)
    {
        if (!HasComp<MapGridComponent>(target))
            return;

        var from = _transform.GetWorldPosition(xform);
        _rallied.Clear();
        var crews = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        var calls = new List<(EntityUid Grid, string Group)>();
        while (crews.MoveNext(out var crew, out var crewXform))
        {
            if (crewXform.GridUid is not { } grid || grid == target || crewXform.MapUid != xform.MapUid
                || HasComp<WGLatticeAnchorStationComponent>(grid) || !_rallied.Add(grid)
                || Vector2.Distance(from, _transform.GetWorldPosition(grid)) > armoury.RallyRange
                || !Heeds(grid, crew.Group) || _crewAlerts.OwnSide(grid, target))
                continue;

            calls.Add((grid, crew.Group));
        }

        // Reported after the walk: an alert changes the crews' components.
        foreach (var (grid, group) in calls)
            _crewAlerts.ReportCall(grid, group, target, Heeds);

        // The formation of a ship that answers hears of it too, and may be fighting the station itself.
        bool Heeds(EntityUid grid, string group) => !comp.Hostiles.ContainsKey(grid) && !_foes.Contains(grid)
                                                    && !_crewAlerts.IsFighting(grid, group, station);
    }

    #endregion

    #region Helpers

    /// <summary>Every living mob aboard a grid.</summary>
    private IEnumerable<EntityUid> Aboard(EntityUid grid)
    {
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } attached)
                continue;

            var mob = BodyOf(attached);
            if (HasComp<MobStateComponent>(mob) && Transform(mob).GridUid == grid)
                yield return mob;
        }
    }

    /// <summary>Whether a ship's shield field stands.</summary>
    private bool ShieldRaised(EntityUid grid)
    {
        return TryComp<ShipShieldedComponent>(grid, out var shielded)
               && shielded.Shield is { } field && !TerminatingOrDeleted(field)
               && TryComp<PhysicsComponent>(field, out var body) && body.CanCollide;
    }

    /// <summary>Cracks the Ward of a Scion shielding a ship, if one does.</summary>
    private void CrackWard(EntityUid grid, float cracks)
    {
        if (cracks > 0f
            && TryComp<ShipShieldedComponent>(grid, out var shielded)
            && shielded.Source is { } source
            && TryComp<WGWardComponent>(source, out var ward)
            && TryComp<WGMonolithComponent>(source, out var monolith))
            _ward.Fracture((source, ward), monolith, cracks);
    }

    /// <summary>Hits a ship at a point; a raised shield and Ward pay first. Returns whether the hull was hit.</summary>
    private bool Smite(EntityUid grid, MapCoordinates at, float shieldDamage, float cracks, string explosion, float intensity,
        float slope, float maxTile, EntityUid? cause)
    {
        var through = 1f;
        if (ShieldRaised(grid))
        {
            CrackWard(grid, cracks);
            var left = _shields.AbsorbWolfgateFieldHit(grid, at.Position, shieldDamage, 1f);
            through = shieldDamage > 0f ? Math.Clamp(left / shieldDamage, 0f, 1f) : 1f;
            if (through <= 0.01f)
            {
                Tear(at, WGLatticeTear.Shield);
                return false;
            }
        }

        // No blasts at an anchor's own door.
        if (!NearAnchorStation(at, AnchorBlastClear))
            _explosion.QueueExplosion(at, explosion, intensity * through, slope, maxTile, cause);

        Tear(at, WGLatticeTear.Hull);
        return true;
    }

    /// <summary>How near an anchor station's hull an anchor's own fire may burst, in metres.</summary>
    private const float AnchorBlastClear = 12f;

    /// <summary>Whether a point lies on an anchor station or within a margin of its hull.</summary>
    private bool NearAnchorStation(MapCoordinates at, float margin)
    {
        var stations = EntityQueryEnumerator<WGLatticeAnchorStationComponent, MapGridComponent, TransformComponent>();
        while (stations.MoveNext(out var uid, out _, out var grid, out var xform))
        {
            if (xform.MapID == at.MapId && _transform.GetWorldMatrix(xform).TransformBox(grid.LocalAABB).Enlarged(margin).Contains(at.Position))
                return true;
        }

        return false;
    }

    /// <summary>A point of standing hull on a grid: a few tries at random, else its middle.</summary>
    private EntityCoordinates HullPoint(Entity<MapGridComponent> grid)
    {
        var box = grid.Comp.LocalAABB;
        for (var i = 0; i < 8; i++)
        {
            var point = new Vector2(_random.NextFloat(box.Left, box.Right), _random.NextFloat(box.Bottom, box.Top));
            if (_maps.TryGetTileRef(grid, grid.Comp, _maps.LocalToTile(grid, grid.Comp, new EntityCoordinates(grid, point)), out var tile)
                && !tile.Tile.IsEmpty)
                return new EntityCoordinates(grid, point);
        }

        return new EntityCoordinates(grid, box.Center);
    }

    /// <summary>Plays a sound to everyone in range of a point, quieter the farther they are.</summary>
    private void PlayAround(MapCoordinates at, SoundSpecifier sound, float range, float loudest)
    {
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } mob)
                continue;

            var mobAt = _transform.GetMapCoordinates(mob);
            if (mobAt.MapId != at.MapId)
                continue;

            var distance = Vector2.Distance(mobAt.Position, at.Position);
            if (distance <= range)
                _audio.PlayGlobal(sound, session, AudioParams.Default.WithVolume(loudest - 18f * distance / range));
        }
    }

    /// <summary>Tells everyone aboard a ship something, large.</summary>
    private void WarnAboard(EntityUid grid, string key)
    {
        var text = Loc.GetString(key);
        foreach (var mob in Aboard(grid))
            _popup.PopupEntity(text, mob, mob, PopupType.LargeCaution);
    }

    #endregion
}
