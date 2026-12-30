using System.Linq;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.ShipPa;
using Content.Server._WG.ShipShields;
using Content.Server._WG.Tether;
using Content.Server._WG.TractorBeam;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.DeviceLinking.Components;
using Content.Server.Physics.Controllers;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.SafeZones;
using Content.Shared._WG.ShipModules;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Hitscan.Systems;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.SafeZones;

/// <summary>What a ship did in a safe zone.</summary>
public enum WGSafeZoneOffence : byte
{
    /// <summary>Fired a ship gun inside the zone.</summary>
    Fired,

    /// <summary>Hit the station.</summary>
    HitStation,

    /// <summary>Hit a ship inside the zone.</summary>
    HitShip,

    /// <summary>Hit a ship a station has in its beam, wherever that is.</summary>
    HitTowed,

    /// <summary>Tried to cut into a ship inside the zone.</summary>
    Boarded,
}

/// <summary>
/// A station's safe zone. A ship that fires in it is hailed and told to stop; if it fires again after the grace, the
/// station's beam carries it out, or its guns are locked if it can't be moved. A ship shooting back at one that offended
/// first is only warned, and a fight that two ships carried in is left alone. Shots are counted from the ship guns' own shot and hit events, and nothing runs per tick while no
/// ship is warned or held.
/// </summary>
public sealed partial class WGSafeZoneSystem : VirtualController
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ShipPaSystem _pa = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>The least damage of a hit that counts: a mining laser's pulse does less.</summary>
    private const float MinimumHit = 5f;

    /// <summary>A ship is judged at most this often for firing, and as often for hitting any one grid.</summary>
    private static readonly TimeSpan JudgeInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>When a remembered attack is thrown away; a zone counts it for less than this.</summary>
    private static readonly TimeSpan AttackMemory = TimeSpan.FromSeconds(60);

    private static readonly SoundSpecifier HailSound = new SoundPathSpecifier("/Audio/_WG/Hailing/hail_ring.ogg");
    private static readonly Color HailColor = Color.FromHex("#ffbf40");

    private readonly List<Entity<WGSafeZoneComponent>> _zones = new();
    private readonly Dictionary<EntityUid, Offender> _offenders = new();
    private readonly Dictionary<EntityUid, TimeSpan> _judgedFire = new();
    private readonly Dictionary<(EntityUid Attacker, EntityUid Struck), TimeSpan> _judgedHits = new();

    /// <summary>When a ship was last hit by one that offended first: what lets it shoot back at that ship.</summary>
    private readonly Dictionary<(EntityUid Struck, EntityUid Attacker), TimeSpan> _attacks = new();

    /// <summary>Every grid whose guns a station has locked.</summary>
    private readonly HashSet<EntityUid> _silenced = new();
    private readonly HashSet<EntityUid> _ownSide = new();
    private readonly HashSet<EntityUid> _struckSide = new();
    private readonly List<EntityUid> _checking = new();
    private TimeSpan _nextCheck;
    private bool _enabled;

    /// <summary>A ship a station has warned.</summary>
    private sealed class Offender
    {
        /// <summary>The station that warned it.</summary>
        public EntityUid Zone;

        /// <summary>When it last fired or hit something it shouldn't have.</summary>
        public TimeSpan Last;

        /// <summary>From when on its fire is answered: the end of its grace, of its rest once carried out, or of its gun lock.</summary>
        public TimeSpan TakeFrom;

        /// <summary>When it first did anything but shoot back at an attacker. Null for a ship that only defends itself.</summary>
        public TimeSpan? Blamed;

        /// <summary>It fired past its grace; the station acts at the next check.</summary>
        public bool Due;

        /// <summary>What it did last, for the hail when the station acts.</summary>
        public WGSafeZoneOffence Offence;

        /// <summary>When its guns unlock, if they were locked because the beam couldn't take it.</summary>
        public TimeSpan? LockedUntil;
        public Hold? Hold;
    }

    public override void Initialize()
    {
        // Last of all that moves a ship, so nothing else has a say in where a held one goes.
        UpdatesAfter.Add(typeof(MoverController));
        UpdatesAfter.Add(typeof(TractorBeamSystem));
        UpdatesAfter.Add(typeof(TractorBeamStationKeepingSystem));
        UpdatesAfter.Add(typeof(RopeSystem));
        base.Initialize();

        Subs.CVar(_config, SafeZoneCVars.Enabled, value => _enabled = value, true);
        Subs.CVar(_config, SafeZoneCVars.FightLapse, OnFightLapse, true);

        SubscribeLocalEvent<WGSafeZoneComponent, ComponentStartup>(OnZoneStartup);
        SubscribeLocalEvent<WGSafeZoneComponent, ComponentShutdown>(OnZoneShutdown);
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldHit);
        SubscribeLocalEvent<HitscanAmmoComponent, HitscanRaycastFiredEvent>(OnBeamHit, after: [typeof(HitscanReflectSystem)]);
        SubscribeLocalEvent<GunSignalControlComponent, GunShotEvent>(OnSignalGunShot);
        SubscribeLocalEvent<FTLStartedEvent>(OnFtlStarted);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    /// <summary>Whether a station has warned a ship and still remembers it.</summary>
    public bool IsWarned(EntityUid ship) => _offenders.ContainsKey(ship);

    /// <summary>Whether a station's beam has a ship, for its own fire or docked to one it took.</summary>
    public bool IsHeld(EntityUid ship) => _holders.ContainsKey(ship);

    /// <summary>Whether a station has locked a ship's guns.</summary>
    public bool GunsLocked(EntityUid ship) => _silenced.Contains(ship);

    /// <summary>Whether a signal-fired gun is on a ship whose guns are locked. A trap still works.</summary>
    public bool SignalGunLocked(EntityUid gun)
    {
        return _silenced.Count > 0 && Transform(gun).GridUid is { } grid && _silenced.Contains(grid) && !HasComp<WGSafeZoneToolComponent>(gun);
    }

    private void OnZoneStartup(Entity<WGSafeZoneComponent> zone, ref ComponentStartup args)
    {
        _zones.Add(zone);
    }

    private void OnZoneShutdown(Entity<WGSafeZoneComponent> zone, ref ComponentShutdown args)
    {
        _zones.RemoveAll(other => other.Owner == zone.Owner);
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        _offenders.Clear();
        _held.Clear();
        _holders.Clear();
        _silenced.Clear();
        _attacks.Clear();
        _fights.Clear();
        _stopping.Clear();
        _judgedFire.Clear();
        _judgedHits.Clear();
        _nextCheck = TimeSpan.Zero;
        _nextWatch = TimeSpan.Zero;
    }

    /// <summary>
    /// A ship gun fired. Called for every shot of every ship, so all it does for one outside the zones is compare
    /// distances.
    /// </summary>
    public void GunFired(EntityUid gun, EntityUid grid)
    {
        if (_zones.Count == 0 || !_enabled)
            return;

        var xform = Transform(gun);
        if (FindZone(xform.MapUid, TransformSystem.GetWorldPosition(xform)) is not { } zone || zone.Owner == grid)
            return;

        var now = _timing.CurTime;
        if (now < _judgedFire.GetValueOrDefault(grid) || IsTool(gun))
            return;

        Mark(_judgedFire, grid, now);
        Judge(zone, grid, WGSafeZoneOffence.Fired);
    }

    /// <summary>The old signal-fired ship guns have no fire control, so ship heat doesn't report their shots.</summary>
    private void OnSignalGunShot(Entity<GunSignalControlComponent> gun, ref GunShotEvent args)
    {
        if (_zones.Count == 0 || HasComp<FireControllableComponent>(gun))
            return;

        var xform = Transform(gun);
        if (xform.Anchored && xform.GridUid is { } grid)
            GunFired(gun, grid);
    }

    /// <summary>Whether something is a ship's weapon.</summary>
    private bool IsShipGun(EntityUid gun)
    {
        return (HasComp<FireControllableComponent>(gun) || HasComp<GunSignalControlComponent>(gun)) && !IsTool(gun);
    }

    private void OnHullHit(ref WGCrewHullHitEvent args)
    {
        if (args.Damage >= MinimumHit)
            ShipHit(args.Grid, args.AttackerGrid);
    }

    private void OnShieldHit(ref WGShipShieldAttackedEvent args)
    {
        if (_zones.Count > 0 && args.Damage >= MinimumHit && args.Weapon is { } weapon && IsShipGun(weapon))
            ShipHit(args.Grid, args.AttackerGrid);
    }

    /// <summary>A ship's beam on the station itself: a part that can't be damaged reports no hit of its own.</summary>
    private void OnBeamHit(Entity<HitscanAmmoComponent> beam, ref HitscanRaycastFiredEvent args)
    {
        if (_zones.Count == 0 || args.Canceled || args.HitEntities is not { Count: > 0 } hits
            || !IsShipGun(args.Gun) || Transform(args.Gun).GridUid is not { } attacker)
            return;

        foreach (var hit in hits)
        {
            if (!TryComp(hit, out TransformComponent? xform) || xform.GridUid is not { } struck || !HasComp<WGSafeZoneComponent>(struck))
                continue;

            ShipHit(struck, attacker);
            return;
        }
    }

    /// <summary>
    /// A ship's weapon hit a grid. It counts if that is a station with a safe zone, a ship inside one, or a ship a station
    /// has in its beam. A ship hit by one that offended first remembers it, and may shoot back. A hit with both ships outside
    /// is no offence, but may be the start of a fight they carry in.
    /// </summary>
    private void ShipHit(EntityUid struck, EntityUid attacker)
    {
        if (_zones.Count == 0 || !_enabled || struck == attacker)
            return;

        var now = _timing.CurTime;
        var pair = (attacker, struck);
        if (now < _judgedHits.GetValueOrDefault(pair))
            return;

        Entity<WGSafeZoneComponent> zone;
        WGSafeZoneOffence offence;
        if (TryComp<WGSafeZoneComponent>(struck, out var station))
        {
            zone = (struck, station);
            offence = WGSafeZoneOffence.HitStation;
        }
        else if (HolderOf(struck) is { } holder)
        {
            zone = holder;
            offence = WGSafeZoneOffence.HitTowed;
        }
        else
        {
            if (!IsShip(struck))
                return;

            if (FindZone(Transform(struck).MapUid, Centre(struck)) is not { } around)
            {
                if (!IsShip(attacker))
                    return;

                Mark(_judgedHits, pair, now);
                if (!IsInside(attacker, 0f))
                    NoteHitOutside(attacker, struck);
                else if (OffendedFirst(attacker, struck))
                    _attacks[(struck, attacker)] = now;
                return;
            }

            if (IsRaider(struck))
                return;

            zone = around;
            offence = WGSafeZoneOffence.HitShip;
        }

        // A mech in open space can be the attacker too, and a station answers for its own guns.
        if (!HasComp<MapGridComponent>(attacker) || HasComp<WGSafeZoneComponent>(attacker))
            return;

        Mark(_judgedHits, pair, now);
        Judge(zone, attacker, offence, struck);
        if (offence != WGSafeZoneOffence.HitStation && OffendedFirst(attacker, struck))
            _attacks[(struck, attacker)] = now;
    }

    /// <summary>The station whose beam has a ship, if any.</summary>
    private Entity<WGSafeZoneComponent>? HolderOf(EntityUid ship)
    {
        return _holders.TryGetValue(ship, out var taken) && _offenders.TryGetValue(taken, out var offender)
               && TryComp<WGSafeZoneComponent>(offender.Zone, out var zone)
            ? new Entity<WGSafeZoneComponent>(offender.Zone, zone)
            : null;
    }

    /// <summary>
    /// Whether an attacker is to blame for something from before its victim is. A ship that has only shot back is to blame
    /// for nothing, so being shot back at never gives an aggressor a defence. Going on with a fight is no attack. An NPC ship
    /// is never judged, so it attacked first if its victim had nothing to its name by then.
    /// </summary>
    private bool OffendedFirst(EntityUid attacker, EntityUid victim)
    {
        if (FightsOn(attacker, victim, false))
            return false;

        var own = _offenders.GetValueOrDefault(victim)?.Blamed;
        if (IsNpcShip(attacker))
            return own == null || _attacks.ContainsKey((victim, attacker));

        return _offenders.GetValueOrDefault(attacker)?.Blamed is { } since && (own is not { } blamed || since < blamed);
    }

    /// <summary>
    /// Whether an offence is a ship's defence against one that hit it within the last few seconds. What it hits has to be
    /// that attacker, or the station behind it: a hit on any other ship is its own doing. Ships docked together count as one.
    /// </summary>
    private bool Defends(Entity<WGSafeZoneComponent> zone, EntityUid ship, WGSafeZoneOffence offence, EntityUid? struck)
    {
        if (_attacks.Count == 0)
            return false;

        var now = _timing.CurTime;
        var anyone = offence is WGSafeZoneOffence.Fired or WGSafeZoneOffence.HitStation;
        ListAlongside(ship, _ownSide);
        if (!anyone && struck is { } hit)
            ListAlongside(hit, _struckSide);

        foreach (var ((victim, attacker), at) in _attacks)
        {
            if (now - at < zone.Comp.Defence && _ownSide.Contains(victim) && (anyone || _struckSide.Contains(attacker)))
                return true;
        }

        return false;
    }

    private static void Mark<T>(Dictionary<T, TimeSpan> judged, T key, TimeSpan now) where T : notnull
    {
        if (judged.Count > 128)
            judged.Clear();

        judged[key] = now + JudgeInterval;
    }

    /// <summary>The safe zone a point lies in, if any.</summary>
    private Entity<WGSafeZoneComponent>? FindZone(EntityUid? map, Vector2 at, float margin = 0f)
    {
        foreach (var zone in _zones)
        {
            var radius = zone.Comp.Radius + margin;
            if (Transform(zone).MapUid == map && Vector2.DistanceSquared(Centre(zone), at) <= radius * radius)
                return zone;
        }

        return null;
    }

    /// <summary>The middle of a grid, on its map.</summary>
    private Vector2 Centre(EntityUid grid)
    {
        return TryComp<MapGridComponent>(grid, out var comp)
            ? Vector2.Transform(comp.LocalAABB.Center, TransformSystem.GetWorldMatrix(grid))
            : TransformSystem.GetWorldPosition(grid);
    }

    /// <summary>
    /// Warns a ship for its first offence, and marks it for the station to act on if it goes on once its grace is over. A
    /// hit on a towed ship gets no grace. A ship defending itself is warned and no more, and one in a fight it carried in
    /// isn't even warned.
    /// </summary>
    private void Judge(Entity<WGSafeZoneComponent> zone, EntityUid ship, WGSafeZoneOffence offence, EntityUid? struck = null)
    {
        if (_holders.ContainsKey(ship))
            return;

        var now = _timing.CurTime;
        // Fire at a missile, or at someone who attacked it, says nothing about its fights: a ship that wants out of one has to
        // be able to defend itself without keeping it going.
        var intercepts = offence == WGSafeZoneOffence.Fired && UnderMissiles(ship);
        var defends = Defends(zone, ship, offence, struck);
        // Asked before who it is: an NPC ship's shots keep a fight going for the player on the other side too.
        var fighting = offence switch
        {
            WGSafeZoneOffence.Fired => FightsOn(ship, null, !intercepts && !defends),
            WGSafeZoneOffence.HitShip => FightsOn(ship, struck, true),
            WGSafeZoneOffence.HitStation => !defends && IsStray(ship),
            _ => false,
        };
        if (IsRaider(ship))
        {
            zone.Comp.RaidUntil = now + zone.Comp.RaidPause;
            return;
        }

        if (intercepts || fighting || StandsAside(zone) || IsExempt(ship)
            || offence != WGSafeZoneOffence.HitStation && IsStopping(ship, struck))
            return;

        var towed = offence == WGSafeZoneOffence.HitTowed;
        if (!_offenders.TryGetValue(ship, out var known))
        {
            _offenders[ship] = known = new Offender { TakeFrom = now + zone.Comp.Grace };
            SetLabel(ship, false);
            if (defends || !towed)
                Warn(zone, ship, offence, defends);
        }

        known.Zone = zone;
        known.Last = now;
        if (defends)
            return;

        known.Blamed ??= now;
        known.Offence = offence;
        // Shots still in flight when its guns were locked are no reason to lock them again.
        if (known.LockedUntil != null || now < known.TakeFrom && !towed)
            return;

        // Acted on at the next check, not in the middle of a shot or a collision.
        known.Due = true;
        _nextCheck = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextCheck || _offenders.Count == 0 && _attacks.Count == 0 && _fights.Count == 0 && _stopping.Count == 0)
            return;

        _nextCheck = now + CheckInterval;
        WatchFights(now);
        _checking.Clear();
        _checking.AddRange(_offenders.Keys);
        foreach (var ship in _checking)
        {
            Check(ship, _offenders[ship], now);
        }

        foreach (var (attack, at) in _attacks)
        {
            if (now - at > AttackMemory)
                _attacks.Remove(attack);
        }
    }

    /// <summary>Acts on a ship that is due, steers one that is held and forgets one that has behaved for long enough.</summary>
    private void Check(EntityUid ship, Offender offender, TimeSpan now)
    {
        if (TerminatingOrDeleted(ship) || TerminatingOrDeleted(offender.Zone) || !_enabled
            || !TryComp<WGSafeZoneComponent>(offender.Zone, out var comp))
        {
            Drop(ship, offender);
            Forget(ship);
            return;
        }

        Entity<WGSafeZoneComponent> zone = (offender.Zone, comp);
        if (offender.LockedUntil is { } until && (now >= until || StandsAside(zone)))
        {
            offender.LockedUntil = null;
            RefreshGuns(ship);
            if (!GunsLocked(ship))
                Flag(ship, Loc.GetString("wg-safe-zone-unlocked-popup"));
        }

        if (_holders.ContainsKey(ship))
        {
            // One docked to a ship that was taken goes with it, whatever it did itself.
            offender.Due = false;
            if (offender.Hold != null)
                Steer(zone, ship, offender, now);
            return;
        }

        if (offender.Due)
        {
            offender.Due = false;
            if (StandsAside(zone))
                return;

            if (!CanCarry(zone, ship, _group))
                LockGuns(zone, ship, offender, now);
            else if (!TakenByAnother(ship, _group))
                Take(zone, ship, offender, now);
            return;
        }

        if (offender.LockedUntil == null && now >= offender.TakeFrom && now >= offender.Last + comp.Memory)
            Forget(ship);
    }

    /// <summary>Locks the guns of a ship the beam can't take, and leaves it where it is.</summary>
    private void LockGuns(Entity<WGSafeZoneComponent> zone, EntityUid ship, Offender offender, TimeSpan now)
    {
        offender.TakeFrom = now + zone.Comp.GunLock;
        offender.LockedUntil = offender.TakeFrom;
        RefreshGuns(ship);
        StopFights(zone, ship);
        Hail(zone, ship, Loc.GetString("wg-safe-zone-locked", ("ship", _pa.GetShipName(ship)), ("deed", Deed(zone, offender.Offence)),
                ("seconds", (int) zone.Comp.GunLock.TotalSeconds)),
            Loc.GetString("wg-safe-zone-locked-popup", ("station", Name(zone))));
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(zone):station} locked the guns of {ToPrettyString(ship):ship}, which it can't tow ({offender.Offence}). At its guns: {Gunners(ship)}");
    }

    /// <summary>Locks or frees a grid's guns, by whether it is in a beam or serving a gun lock.</summary>
    private void RefreshGuns(EntityUid grid)
    {
        var locked = _holders.ContainsKey(grid) || _offenders.GetValueOrDefault(grid)?.LockedUntil != null;
        if (locked ? _silenced.Add(grid) : _silenced.Remove(grid))
            _tuning.SetExtra(grid, TuningKey, locked ? new WGShipTuning { GunsSilent = true } : null);
    }

    private void Forget(EntityUid ship)
    {
        _offenders.Remove(ship);
        RefreshGuns(ship);
        if (!TerminatingOrDeleted(ship))
            RemComp<WGSafeZoneWarnedComponent>(ship);
    }

    private void SetLabel(EntityUid ship, bool held)
    {
        var label = EnsureComp<WGSafeZoneWarnedComponent>(ship);
        if (label.Held == held)
            return;

        label.Held = held;
        Dirty(ship, label);
    }

    /// <summary>What a ship did, as the station says it.</summary>
    private string Deed(EntityUid station, WGSafeZoneOffence offence)
    {
        return Loc.GetString(offence switch
        {
            WGSafeZoneOffence.HitStation => "wg-safe-zone-deed-station",
            WGSafeZoneOffence.HitShip => "wg-safe-zone-deed-ship",
            WGSafeZoneOffence.HitTowed => "wg-safe-zone-deed-towed",
            WGSafeZoneOffence.Boarded => "wg-safe-zone-deed-boarded",
            _ => "wg-safe-zone-deed-fired",
        }, ("station", Name(station)));
    }

    /// <summary>Hails a ship over what it did, with what comes next.</summary>
    private void Warn(Entity<WGSafeZoneComponent> zone, EntityUid ship, WGSafeZoneOffence offence, bool defends)
    {
        var seconds = (int) zone.Comp.Grace.TotalSeconds;
        var next = defends
            ? Loc.GetString("wg-safe-zone-next-defend")
            : CanCarry(zone, ship, _group)
                ? Loc.GetString("wg-safe-zone-next-beam", ("seconds", seconds))
                : Loc.GetString("wg-safe-zone-next-lock", ("seconds", seconds), ("lock", (int) zone.Comp.GunLock.TotalSeconds));

        Hail(zone, ship, Loc.GetString("wg-safe-zone-warning", ("ship", _pa.GetShipName(ship)), ("deed", Deed(zone, offence)), ("next", next)),
            Loc.GetString("wg-safe-zone-warning-popup", ("station", Name(zone))));
        var manner = defends ? "shooting back" : "unprovoked";
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(zone):station} warned {ToPrettyString(ship):ship} in its safe zone ({offence}, {manner}). At its guns: {Gunners(ship)}");
    }

    /// <summary>Speaks to a ship over its PA, or straight to everyone aboard if it has no speaker, and flags it at its helms and gunnery consoles.</summary>
    private void Hail(EntityUid station, EntityUid ship, string message, string popup)
    {
        if (!_pa.Announce(ship, message, HailSound, Name(station), HailColor))
        {
            var aboard = Filter.Empty().AddInGrid(ship);
            _audio.PlayGlobal(HailSound, aboard, true);
            _chat.DispatchFilteredAnnouncement(aboard, message, ship, Name(station), playSound: false, colorOverride: HailColor);
        }

        Flag(ship, popup);
    }

    /// <summary>Shows a popup at each powered helm and gunnery console of a ship.</summary>
    private void Flag(EntityUid ship, string popup)
    {
        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship && _power.IsPowered(uid))
                _popup.PopupEntity(popup, uid, PopupType.LargeCaution);
        }

        var guns = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (guns.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship && _power.IsPowered(uid))
                _popup.PopupEntity(popup, uid, PopupType.LargeCaution);
        }
    }

    /// <summary>Who has a gunnery console of a ship open, for the admin log.</summary>
    private string Gunners(EntityUid ship)
    {
        var names = new List<string>();
        var consoles = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship)
                continue;

            foreach (var actor in _ui.GetActors(uid, FireControlConsoleUiKey.Key))
            {
                names.Add(ToPrettyString(actor).ToString());
            }
        }

        return names.Count == 0 ? "nobody" : string.Join(", ", names.Distinct());
    }
}
