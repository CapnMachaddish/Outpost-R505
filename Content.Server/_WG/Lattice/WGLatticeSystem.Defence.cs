using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Remade.Gifts;
using Content.Server._WG.Remade.Monolith;
using Content.Shared.Ghost;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Crescent.ShipShields;
using Content.Shared.Construction.Components;
using Content.Shared._WG.Announcements;
using Content.Shared._WG.Lattice;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Lattice;

/// <summary>
/// An anchor station's answer to being shot at, slow to anger. Hits on its shield are counted per ship; after enough
/// of them (<c>StrikeLimit</c>) the station warns the sector it is under fire and turns its lances on that ship. Once its
/// shield is down a few hits (<c>DownStrikeLimit</c>) are enough, wherever on the station they land. It fires only on ships
/// that still have someone alive aboard, and stops once a ship is dead or quiet. The lances fire only from an anchor
/// station. A person on foot who damages the station is answered at once, and any ship carrying a piece of a Monolith (a
/// Scion, a Prime, a splinter, a rooted shard), crewed or not, is fired on at once within the profile's
/// <c>ScionRange</c>; the lances' bolts crack a Ward until it shatters. Central and anything near it are never fired on
/// for a Monolith aboard.
/// </summary>
public sealed partial class WGLatticeSystem
{
    [Dependency] private FireControlSystem _fireControl = default!;
    [Dependency] private WGCrewSystem _crew = default!;

    /// <summary>How long before the same trespasser is named again.</summary>
    private static readonly TimeSpan TrespassRepeat = TimeSpan.FromMinutes(5);

    /// <summary>Least time between two trespass announcements for one station; everyone who came aboard meanwhile goes in the next.</summary>
    private static readonly TimeSpan TrespassAlertGap = TimeSpan.FromMinutes(10);

    /// <summary>Seconds between the lances' aiming passes.</summary>
    private const float DefenceInterval = 0.25f;

    /// <summary>Damage a ship does to several parts of a station within this time is one hit, so one blast isn't many.</summary>
    private static readonly TimeSpan DirectHitGap = TimeSpan.FromSeconds(0.25);

    private float _defenceAccumulator;
    private readonly List<EntityUid> _expired = new();

    /// <summary>Margin past Central's circle where Monolith carriers are left alone, in metres.</summary>
    private const float CentralClear = 600f;

    /// <summary>Grids carrying a piece of a Monolith this pass, and whether each is crewed, once asked.</summary>
    private readonly HashSet<EntityUid> _scionShips = new();
    private readonly Dictionary<EntityUid, bool> _scionCrewed = new();

    /// <summary>Every ship any station is fighting or answering this pass; these draw the beams and the Hymnbreaker.</summary>
    private readonly HashSet<EntityUid> _foes = new();

    private void InitializeDefence()
    {
        SubscribeLocalEvent<WGLatticeDefenceWeaponComponent, ShotAttemptedEvent>(OnLanceShotAttempted);
    }

    /// <summary>A lance taken off its anchor station is dead weight.</summary>
    private void OnLanceShotAttempted(Entity<WGLatticeDefenceWeaponComponent> ent, ref ShotAttemptedEvent args)
    {
        if (Transform(ent.Owner).GridUid is not { } grid || !HasComp<WGLatticeAnchorStationComponent>(grid))
            args.Cancel();
    }

    /// <summary>Counts a hit on a station from a grid; enough of them and the station says it is under fire.</summary>
    public void Strike(EntityUid station, EntityUid? attacker, float weight)
    {
        // Another anchor's stray bolts are not an attack: the stations never turn on each other.
        if (attacker is not { } enemy
            || enemy == station
            || HasComp<WGLatticeAnchorStationComponent>(enemy)
            || !Exists(enemy)
            || !TryComp<WGLatticeAnchorStationComponent>(station, out var comp)
            || !TryGetProfile(station, out var profile))
            return;

        var now = _timing.CurTime;
        var strikes = comp.Strikes.TryGetValue(enemy, out var last) && (now - last.Last).TotalSeconds < profile.StrikeWindow
            ? last.Strikes
            : 0f;
        strikes += weight;
        comp.Strikes[enemy] = (strikes, now);

        // Every ship that keeps firing is remembered as an attacker, for when the shield gives.
        comp.Hostiles[enemy] = now + TimeSpan.FromSeconds(profile.HostileSeconds);

        if (strikes >= profile.StrikeLimit && now >= comp.NextAlert)
        {
            comp.NextAlert = now + TimeSpan.FromSeconds(profile.AlertCooldown);
            Alert(station, comp, "wg-lattice-defence-under-fire", enemy, false);
        }
    }

    /// <summary>
    /// Something hit the station directly: it alerts the sector, calls its drones and turns its lances on the attacker at
    /// once, shield or no shield. The attacker is the ship it hit from, or the person themselves if they are on foot.
    /// </summary>
    public void Provoke(EntityUid station, EntityUid? origin)
    {
        if (!TryComp<WGLatticeAnchorStationComponent>(station, out var comp)
            || !TryGetProfile(station, out var profile))
            return;

        var now = _timing.CurTime;
        if (origin is not { } source || Attacker(station, source) is not { } enemy)
        {
            // Untraceable, but the sector still hears it.
            if (now >= comp.NextAlert)
            {
                comp.NextAlert = now + TimeSpan.FromSeconds(profile.AlertCooldown);
                Alert(station, comp, "wg-lattice-defence-struck", null, true);
            }

            return;
        }

        // Whoever is answered at once counts as past the limit; others' stray hits still count as strays.
        var struck = comp.Strikes.TryGetValue(enemy, out var last) ? last.Strikes : 0f;
        comp.Strikes[enemy] = (MathF.Max(struck, profile.StrikeLimit), now);
        comp.Hostiles[enemy] = now + TimeSpan.FromSeconds(profile.HostileSeconds);
        comp.ProvokedUntil = now + TimeSpan.FromSeconds(profile.HostileSeconds);
        // Engaged either way, so the defence pass doesn't raise a second alarm while this one's cooldown runs.
        var alarm = !comp.Engaged && now >= comp.NextAlert;
        comp.Engaged = true;
        if (alarm)
        {
            comp.NextAlert = now + TimeSpan.FromSeconds(profile.AlertCooldown);
            Alert(station, comp, "wg-lattice-defence", enemy, true);
        }

        Defend(station, enemy);
    }

    /// <summary>
    /// With the shield down a ship's stray shots land on the station itself, so they are only counted, like hits on the
    /// shield. False if this hit isn't one of those and has to be answered at once.
    /// </summary>
    private bool CountStray(EntityUid station, EntityUid? origin)
    {
        if (origin is not { } source
            || !TryComp<WGLatticeAnchorStationComponent>(station, out var comp)
            || !ShieldDown(station)
            || Attacker(station, source) is not { } enemy
            || !HasComp<MapGridComponent>(enemy))
            return false;

        if (!comp.Strikes.TryGetValue(enemy, out var last) || _timing.CurTime - last.Last >= DirectHitGap)
            Strike(station, enemy, 1f);

        return true;
    }

    /// <summary>
    /// What a station shoots back at for a hit from this source: the person who fired a hand weapon, wherever they stand, so a
    /// ship's other crew aren't caught up in it; or the ship a mounted gun fired from.
    /// </summary>
    private EntityUid? Attacker(EntityUid station, EntityUid source)
    {
        if (!Exists(source))
            return null;

        // A hitscan gun names itself as the origin; it is whoever holds it.
        source = _crew.Wielder(source);

        var grid = Transform(source).GridUid;
        EntityUid enemy;
        if (HasComp<MobStateComponent>(source))
            enemy = source;
        else if (grid is { } from && from != station && !HasComp<MapComponent>(from))
            enemy = from;
        else
            return null;

        return HasComp<WGLatticeAnchorStationComponent>(enemy) ? null : enemy;
    }

    /// <summary>Every so often marks what can be damaged on each station, so builds and repairs are covered too.</summary>
    private void MarkParts(TimeSpan now)
    {
        var stations = EntityQueryEnumerator<WGLatticeAnchorStationComponent, TransformComponent>();
        while (stations.MoveNext(out _, out var comp, out var xform))
        {
            if (now < comp.NextMark)
                continue;

            comp.NextMark = now + TimeSpan.FromSeconds(30);
            // Only what stands on the station itself, not the whole world.
            var children = xform.ChildEnumerator;
            while (children.MoveNext(out var uid))
            {
                if (HasComp<DamageableComponent>(uid)
                    && !HasComp<WGLatticeAnchorComponent>(uid)
                    && !HasComp<MobStateComponent>(uid))
                    EnsureComp<WGLatticeStationPartComponent>(uid);

                // The hardpoints and their lances can't be unbolted and carried off.
                if (HasComp<AnchorableComponent>(uid)
                    && (HasComp<HardpointComponent>(uid) || HasComp<WGLatticeDefenceWeaponComponent>(uid)))
                    RemCompDeferred<AnchorableComponent>(uid);
            }
        }
    }

    /// <summary>Announces something about a station to the sector.</summary>
    private void Alert(EntityUid station, WGLatticeAnchorStationComponent comp, string key, EntityUid? enemy, bool flash)
    {
        var anchor = Exists(comp.Core) ? Name(comp.Core) : Name(station);
        var attacker = enemy is { } ship && Exists(ship) ? Name(ship) : Loc.GetString("wg-lattice-defence-unknown");
        var text = Loc.GetString(key, ("anchor", anchor), ("attacker", attacker));
        // Only a direct hit sounds the alarm; shield fire is a silent banner.
        _chat.DispatchGlobalAnnouncement(text, Loc.GetString("wg-lattice-chip-sender"), flash, flash ? BreachSound : null, Color.FromHex("#d030a0"));
        RaiseNetworkEvent(new WGAnnouncementChipEvent
        {
            Level = flash ? WGAnnounceChipLevel.Warning : WGAnnounceChipLevel.Advisory,
            Accent = Color.FromHex("#d030a0"),
            Title = Loc.GetString("wg-lattice-defence-title"),
            Text = text,
            Sender = Loc.GetString("wg-lattice-chip-sender"),
            Duration = 20f,
            Flash = flash,
        });
    }

    /// <summary>Whether a station's shield is down: no emitter, or no field standing.</summary>
    public bool ShieldDown(EntityUid station)
    {
        var shields = EntityQueryEnumerator<WGLatticeAnchorShieldComponent, ShipShieldEmitterComponent, TransformComponent>();
        while (shields.MoveNext(out _, out _, out var emitter, out var xform))
        {
            if (xform.GridUid != station)
                continue;

            if (emitter.Shield is { } field
                && !TerminatingOrDeleted(field)
                && (!TryComp<PhysicsComponent>(field, out var body) || body.CanCollide))
                return false;
        }

        return true;
    }

    /// <summary>Whether a ship still has anyone alive aboard to fight back: a player or an NPC crewman.</summary>
    private bool Crewed(EntityUid grid)
    {
        // A person on foot is their own crew.
        if (TryComp<MobStateComponent>(grid, out var self))
            return self.CurrentState != MobState.Dead;

        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out var state, out var xform))
        {
            if (xform.GridUid == grid
                && state.CurrentState != MobState.Dead
                && (HasComp<ActorComponent>(uid) || HasComp<ActiveNPCComponent>(uid)))
                return true;
        }

        return false;
    }

    /// <summary>Every quarter second: forgets quiet attackers and picks each station's target.</summary>
    private void UpdateDefence(float frameTime)
    {
        _defenceAccumulator += frameTime;
        if (_defenceAccumulator < DefenceInterval)
            return;

        _defenceAccumulator = 0f;
        var now = _timing.CurTime;
        MarkParts(now);
        FindScionShips();
        _foes.Clear();
        var stations = EntityQueryEnumerator<WGLatticeAnchorStationComponent, TransformComponent>();
        while (stations.MoveNext(out var uid, out var comp, out var xform))
        {
            if (now >= comp.NextTrespassCheck)
            {
                comp.NextTrespassCheck = now + TimeSpan.FromSeconds(1);
                CheckTrespass(uid, comp, now);
            }

            ForgetQuiet(comp, now);
            if (!TryGetProfile(uid, out var profile))
                continue;

            if (Disarmed(xform.MapUid))
            {
                comp.Target = null;
                continue;
            }

            // Shield down: anyone with a few hits. Shield up: only those past the strike limit.
            var down = comp.Hostiles.Count > 0 && ShieldDown(uid);
            var angered = down || comp.Hostiles.Count > 0 && now < comp.ProvokedUntil;

            // Only a station fighting for itself rouses its neighbours.
            var own = HuntScions(uid, comp, xform, now) ?? Retaliate(uid, comp, xform, profile, angered, down);
            var target = own ?? Assisting(comp, xform, profile, now);
            comp.Target = target;
            foreach (var enemy in comp.Hostiles.Keys)
            {
                if (HasComp<MapGridComponent>(enemy) && Answering(comp, profile, enemy, down))
                    _foes.Add(enemy);
            }

            if (target is { } aim)
            {
                _foes.Add(aim);
                FireLances(uid, aim);
            }

            UpdateArmoury(uid, comp, xform, profile, own != null, now);
        }

        UpdateWaves(now);
        UpdateBeams(now);
    }

    /// <summary>Whether the anchors on a map hold their fire.</summary>
    private bool Disarmed(EntityUid? map)
    {
        return map is { } uid && TryComp<WGLatticeFieldComponent>(uid, out var field) && field.Disarmed;
    }

    /// <summary>Drops attackers that have been quiet past their time.</summary>
    private void ForgetQuiet(WGLatticeAnchorStationComponent comp, TimeSpan now)
    {
        if (comp.Hostiles.Count == 0)
        {
            comp.Engaged = false;
            return;
        }

        _expired.Clear();
        foreach (var (enemy, until) in comp.Hostiles)
        {
            if (now >= until || TerminatingOrDeleted(enemy))
                _expired.Add(enemy);
        }

        foreach (var enemy in _expired)
        {
            comp.Hostiles.Remove(enemy);
            comp.Strikes.Remove(enemy);
        }
    }

    /// <summary>Whether the station fights back at an attacker: once it is past the strike limit, which is lower with the shield down.</summary>
    private static bool Answering(WGLatticeAnchorStationComponent comp, WGLatticeProfilePrototype profile, EntityUid enemy, bool down)
    {
        return comp.Strikes.TryGetValue(enemy, out var struck)
               && struck.Strikes >= (down ? profile.DownStrikeLimit : profile.StrikeLimit);
    }

    /// <summary>The nearest crewed attacker in reach that the station is answering.</summary>
    private EntityUid? Retaliate(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform,
        WGLatticeProfilePrototype profile, bool angered, bool down)
    {
        if (comp.Hostiles.Count == 0)
            return null;

        var from = _transform.GetWorldPosition(xform);
        EntityUid? target = null;
        var best = profile.DefenceRange;
        foreach (var enemy in comp.Hostiles.Keys)
        {
            if (!Answering(comp, profile, enemy, down))
                continue;

            var enemyXform = Transform(enemy);
            if (enemyXform.MapUid != xform.MapUid)
                continue;

            var distance = Vector2.Distance(from, _transform.GetWorldPosition(enemyXform));
            if (distance > best || !Crewed(enemy))
                continue;

            best = distance;
            target = enemy;
        }

        if (target is not { } aim)
        {
            if (!angered)
                comp.Engaged = false;

            return null;
        }

        if (!comp.Engaged)
        {
            comp.Engaged = true;
            Alert(station, comp, angered ? "wg-lattice-defence" : "wg-lattice-defence-answering", aim, true);
            Defend(station, aim);
        }

        return target;
    }

    /// <summary>A neighbour's target, while it is still fought, crewed and in this station's reach.</summary>
    private EntityUid? Assisting(WGLatticeAnchorStationComponent comp, TransformComponent xform, WGLatticeProfilePrototype profile, TimeSpan now)
    {
        if (comp.Assist is not { } ship || now >= comp.AssistUntil || TerminatingOrDeleted(ship))
        {
            comp.Assist = null;
            return null;
        }

        var shipXform = Transform(ship);
        if (shipXform.MapUid != xform.MapUid
            || Vector2.Distance(_transform.GetWorldPosition(xform), _transform.GetWorldPosition(shipXform)) > profile.DefenceRange
            || !Crewed(ship))
            return null;

        return ship;
    }

    /// <summary>Lists grids carrying a Scion, Prime, splinter or rooted shard, except at or near Central.</summary>
    private void FindScionShips()
    {
        _scionShips.Clear();
        _scionCrewed.Clear();
        var monoliths = EntityQueryEnumerator<WGMonolithComponent, TransformComponent>();
        while (monoliths.MoveNext(out _, out var xform))
            AddCarrier(xform);

        var shards = EntityQueryEnumerator<WGMonolithShardComponent, TransformComponent>();
        while (shards.MoveNext(out var shard, out var xform))
        {
            if (shard.Deployed)
                AddCarrier(xform);
        }
    }

    private void AddCarrier(TransformComponent xform)
    {
        if (xform.GridUid is not { } grid || _scionShips.Contains(grid) || HasComp<MapComponent>(grid)
            || HasComp<WGLatticeAnchorStationComponent>(grid) || _corruption.IsMainStation(grid) || NearCentral(grid))
            return;

        _scionShips.Add(grid);
    }

    /// <summary>Whether a grid is inside Central's circle or within <see cref="CentralClear"/> of it.</summary>
    private bool NearCentral(EntityUid grid)
    {
        var xform = Transform(grid);
        return xform.MapUid is { } map && TryComp<WGLatticeFieldComponent>(map, out var field) && field.CentralRadius > 0f
               && Vector2.Distance(_transform.GetWorldPosition(xform), field.CentralCentre) <= field.CentralRadius + CentralClear;
    }

    /// <summary>Whether a Monolith carrier has anyone alive aboard, cached for the pass.</summary>
    private bool ScionCrewed(EntityUid ship)
    {
        if (!_scionCrewed.TryGetValue(ship, out var crewed))
            _scionCrewed[ship] = crewed = Crewed(ship);

        return crewed;
    }

    /// <summary>The nearest Monolith carrier within <c>ScionRange</c>; alerts and calls drones on first sight.</summary>
    private EntityUid? HuntScions(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform, TimeSpan now)
    {
        EntityUid? target = null;
        if (_scionShips.Count > 0 && TryGetProfile(station, out var profile))
        {
            var from = _transform.GetWorldPosition(xform);
            var best = profile.ScionRange;
            foreach (var ship in _scionShips)
            {
                var shipXform = Transform(ship);
                if (shipXform.MapUid != xform.MapUid)
                    continue;

                var distance = Vector2.Distance(from, _transform.GetWorldPosition(shipXform));
                if (distance > best)
                    continue;

                best = distance;
                target = ship;
            }

            if (target is { } aim && comp.ScionTarget != aim)
            {
                comp.ScionTarget = aim;
                if (now >= comp.NextScionAlert)
                {
                    comp.NextScionAlert = now + TimeSpan.FromSeconds(profile.AlertCooldown);
                    Alert(station, comp, "wg-lattice-defence-scion", aim, true);
                }

                Defend(station, aim);
            }
        }

        if (target == null)
            comp.ScionTarget = null;

        return target;
    }

    /// <summary>
    /// Names the players aboard the station to the sector: everyone who came aboard since the last announcement in one line,
    /// no more than every two minutes, and each person again only after a few minutes.
    /// </summary>
    private void CheckTrespass(EntityUid station, WGLatticeAnchorStationComponent comp, TimeSpan now)
    {
        // An expired entry already lets them be named again, so dropping it changes nothing but the memory.
        _expired.Clear();
        foreach (var (named, until) in comp.Trespassers)
        {
            if (now >= until || TerminatingOrDeleted(named))
                _expired.Add(named);
        }

        foreach (var named in _expired)
        {
            comp.Trespassers.Remove(named);
        }

        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var state, out var xform))
        {
            if (xform.GridUid != station || state.CurrentState == MobState.Dead || HasComp<GhostComponent>(uid)
                || comp.Trespassers.TryGetValue(uid, out var next) && now < next)
                continue;

            comp.Trespassers[uid] = now + TrespassRepeat;
            comp.PendingTrespassers.Add(uid);
        }

        comp.PendingTrespassers.RemoveAll(uid => TerminatingOrDeleted(uid));
        if (comp.PendingTrespassers.Count == 0 || now < comp.NextTrespassAlert)
            return;

        comp.NextTrespassAlert = now + TrespassAlertGap;
        var names = string.Join(", ", comp.PendingTrespassers.ConvertAll(uid => Name(uid)));
        comp.PendingTrespassers.Clear();
        var anchor = Exists(comp.Core) ? Name(comp.Core) : Name(station);
        var text = Loc.GetString("wg-lattice-trespass", ("anchor", anchor), ("attacker", names));
        _chat.DispatchGlobalAnnouncement(text, Loc.GetString("wg-lattice-chip-sender"), false, colorOverride: Color.FromHex("#d030a0"));
    }

    /// <summary>Fires every lance on a station at a grid, leading it by its speed.</summary>
    private void FireLances(EntityUid station, EntityUid target)
    {
        var targetXform = Transform(target);
        var targetPos = _transform.GetWorldPosition(targetXform);
        var velocity = TryComp<PhysicsComponent>(target, out var body) ? body.LinearVelocity : Vector2.Zero;
        var lances = EntityQueryEnumerator<WGLatticeDefenceWeaponComponent, TransformComponent>();
        while (lances.MoveNext(out var lance, out _, out var xform))
        {
            if (xform.GridUid != station || !xform.Anchored)
                continue;

            var from = _transform.GetWorldPosition(xform);
            var speed = TryComp<GunComponent>(lance, out var gun) ? MathF.Max(gun.ProjectileSpeedModified, 1f) : 500f;
            var lead = targetPos + velocity * (Vector2.Distance(from, targetPos) / speed);
            _fireControl.AttemptFire(lance, lance, _transform.ToCoordinates(new Robust.Shared.Map.MapCoordinates(lead, xform.MapID)), noServer: true);
        }
    }

    private bool TryGetProfile(EntityUid station, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out WGLatticeProfilePrototype? profile)
    {
        profile = null;
        return Transform(station).MapUid is { } map
               && TryComp<WGLatticeFieldComponent>(map, out var field)
               && _proto.TryIndex(field.Profile, out profile);
    }
}
