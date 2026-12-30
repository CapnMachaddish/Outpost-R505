using System.Linq;
using Content.Server._Mono.FireControl;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server._WG.ShipShields;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// A ship's alert: the vessels firing on it, zone intruders, docking threats and stray hits, and whether each crew
/// aboard is alerted. A crew is also alerted while its numob senses know a hostile aboard: numob tells the crew of each
/// new one (<see cref="MobGroupContactEvent"/>), and it stays known while a crewman aboard still knows it. Nothing is
/// shared back to the crew from here.
/// </summary>
public sealed partial class WGCrewAlertSystem : EntitySystem
{
    [Dependency] private Robust.Shared.Prototypes.IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGCrewEscortSystem _escorts = default!;
    [Dependency] private WGCrewShipStatusSystem _status = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewStealthSystem _stealth = default!;
    [Dependency] private WGCrewSparedSystem _spared = default!;
    [Dependency] private WGCrewObjectiveSystem _orders = default!;

    /// <summary>The <see cref="MobAggroSystem"/> owner of the hostility a crew holds for whoever breaks its ship up.</summary>
    public const string BreakingAggro = "crew-breaking";

    private static readonly TimeSpan Decay = TimeSpan.FromSeconds(60);
    private readonly Dictionary<(EntityUid Grid, string Group), Alert> _alerts = new();
    /// <summary>Hostiles numob's senses newly told a crewman of, announced on the next update outside the sense pass.</summary>
    private readonly List<(EntityUid Mob, EntityUid Hostile)> _contacts = new();
    private readonly Dictionary<(EntityUid Grid, string Group), List<EntityUid>> _fresh = new();
    private readonly List<EntityUid> _expired = new();
    private TimeSpan _nextPoll;
    [Dependency] private Robust.Shared.Random.IRobustRandom _random = default!;

    private bool _zoneReport;

    /// <summary>Whether a crew aboard a particular grid has an active shared alert.</summary>
    public bool IsAlerted(EntityUid grid, string group) => _alerts.ContainsKey((grid, group));

    /// <summary>True while the alert of a patrol zone report is being raised: a warning, not an attack on the ship.</summary>
    public bool InZoneReport => _zoneReport;

    /// <summary>Whether a vessel is hostile only because a patrol zone reported it, and has not fired on the ship.</summary>
    public bool IsZoneThreat(EntityUid grid, string group, EntityUid ship) =>
        _alerts.TryGetValue((grid, group), out var alert) && alert.Zone.Contains(ship);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldHit);
        SubscribeLocalEvent<MobGroupContactEvent>(OnGroupContact);
        SubscribeLocalEvent<MobGroupContactLostEvent>(OnContactLost);
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ =>
        {
            _alerts.Clear();
            _contacts.Clear();
            _fresh.Clear();
            _nextPoll = TimeSpan.Zero;
        });
        _nextPoll = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat()); // random phase so the 1 Hz crew sweeps don't share a tick
    }

    /// <summary>Returns vessels with unexpired incoming fire or an active hostile docking response.</summary>
    public EntityUid[] GetHostileShips(EntityUid grid, string group)
    {
        if (TerminatingOrDeleted(grid) || !_alerts.TryGetValue((grid, group), out var alert))
            return Array.Empty<EntityUid>();
        var now = _timing.CurTime;
        var ships = new List<EntityUid>();
        foreach (var (ship, until) in alert.Vessels)
        {
            if (now < until && ValidShip(grid, ship, true, !alert.Zone.Contains(ship)))
                ships.Add(ship);
        }
        foreach (var ship in alert.DockingVessels)
        {
            if (!ships.Contains(ship) && EntityManager.System<WGCrewSecuritySystem>().IsHostileDockingTarget(grid, group, ship)
                && ValidShip(grid, ship, false))
                ships.Add(ship);
        }
        return ships.ToArray();
    }

    /// <summary>Explicit incoming fire permits retaliation even against a normally friendly company.</summary>
    public bool IsHostileShip(EntityUid grid, string group, EntityUid target)
    {
        if (TerminatingOrDeleted(grid) || !_alerts.TryGetValue((grid, group), out var alert))
            return false;
        var attacked = alert.Vessels.TryGetValue(target, out var until) && _timing.CurTime < until;
        if (!attacked && (!alert.DockingVessels.Contains(target)
                || !EntityManager.System<WGCrewSecuritySystem>().IsHostileDockingTarget(grid, group, target)))
            return false;
        return ValidShip(grid, target, attacked, attacked && !alert.Zone.Contains(target));
    }

    /// <summary>
    /// A formation partner stays an ally unless it fired on this ship within the attack window. A vessel that has
    /// <paramref name="fired"/> on the ship is a target however far off it is: a crew that only deters attackers still
    /// answers one shooting at it from beyond its reach, and lets it go once its fire stops or it is past
    /// <see cref="WGCrewShipStatusSystem.ShooterReach"/> times that range. Zone intruders and docking threats keep the
    /// disengage range.
    /// </summary>
    private bool ValidShip(EntityUid grid, EntityUid ship, bool attacked, bool fired = false)
    {
        return !TerminatingOrDeleted(ship) && IsVessel(ship) && !_stealth.ShipUnseen(ship) && !_status.ShouldDisengage(grid, ship, range: !fired, shooter: fired)
            && Transform(ship).MapID == Transform(grid).MapID && (attacked || !_escorts.AreInFormation(grid, ship))
            && IsFoe(grid, ship);
    }

    /// <summary>How long a foe-limited crew's answer about a ship holds before it is checked again.</summary>
    private static readonly TimeSpan FoeCheckLifetime = TimeSpan.FromSeconds(1);

    /// <summary>Recent answers to <see cref="IsFoe"/>, by crew grid and ship.</summary>
    private readonly Dictionary<(EntityUid Grid, EntityUid Ship), (TimeSpan Until, bool Foe)> _foeChecks = new();

    /// <summary>Whether a foe-limited crew may fight a ship: no players aboard and one of its foes is.</summary>
    public bool IsFoe(EntityUid grid, EntityUid ship)
    {
        if (!TryComp<WGCrewFoesComponent>(grid, out var foes))
            return true;

        // Every gunner asks on every scan, and each answer walks the game's players and NPCs: answers are kept briefly.
        var now = _timing.CurTime;
        if (_foeChecks.TryGetValue((grid, ship), out var known) && now < known.Until)
            return known.Foe;

        if (_foeChecks.Count > 512)
            _foeChecks.Clear();

        var foe = FindFoe(ship, foes);
        _foeChecks[(grid, ship)] = (now + FoeCheckLifetime, foe);
        return foe;
    }

    private bool FindFoe(EntityUid ship, WGCrewFoesComponent foes)
    {
        // Players first, ghosts aside: there are few of them, and the crew scan can then stop at the first foe it finds.
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var player, out _, out var xform))
        {
            if (xform.GridUid == ship && !HasComp<Content.Shared.Ghost.GhostComponent>(player))
                return false;
        }

        var crew = EntityQueryEnumerator<Content.Shared.NPC.Components.NpcFactionMemberComponent, TransformComponent>();
        while (crew.MoveNext(out _, out var member, out var xform))
        {
            if (xform.GridUid == ship && member.Factions.Any(faction => foes.Factions.Contains(faction.Id)))
                return true;
        }

        return false;
    }

    /// <summary>Whether an alerted crew's numob senses know the mob aboard.</summary>
    public bool IsSharedHostile(EntityUid grid, string group, EntityUid target) =>
        _alerts.TryGetValue((grid, group), out var alert) && alert.Known.Contains(target);

    /// <summary>The living hostiles aboard an alerted crew's numob senses know.</summary>
    public IReadOnlyCollection<EntityUid> GetSharedHostiles(EntityUid grid, string group) =>
        _alerts.TryGetValue((grid, group), out var alert) ? alert.Known : (IReadOnlyCollection<EntityUid>) Array.Empty<EntityUid>();

    /// <summary>Whether a vessel has fired ship weapons on this ship within the attack window, not merely been reported.</summary>
    public bool FiredShipGuns(EntityUid grid, string group, EntityUid ship) =>
        _alerts.TryGetValue((grid, group), out var alert) && alert.Fired.TryGetValue(ship, out var until)
        && _timing.CurTime < until;

    /// <summary>Whether an active attacker struck after a boarding or seizure boundary.</summary>
    public bool IsAttackerAfter(EntityUid grid, EntityUid attacker, TimeSpan since)
    {
        var now = _timing.CurTime;
        foreach (var (key, alert) in _alerts)
        {
            if (key.Grid == grid && !alert.Zone.Contains(attacker)
                && alert.Vessels.TryGetValue(attacker, out var until) && now < until
                && alert.AttackAt.TryGetValue(attacker, out var attackAt) && attackAt >= since)
                return true;
        }

        return false;
    }

    /// <summary>Stops a crew from pursuing or firing on a vessel released into sanctuary.</summary>
    public void ReleaseVessel(EntityUid grid, string group, EntityUid vessel)
    {
        if (_alerts.TryGetValue((grid, group), out var alert))
        {
            alert.Vessels.Remove(vessel);
            alert.Zone.Remove(vessel);
            alert.Fired.Remove(vessel);
            alert.AttackAt.Remove(vessel);
            alert.DockingVessels.Remove(vessel);
        }

        _warningShots.Remove((grid, vessel));
    }

    /// <summary>Ship weapons are fire-controlled or mounted on a grid; carried guns are personal.</summary>
    public bool IsShipWeapon(EntityUid? weapon)
    {
        if (weapon is not { } uid || TerminatingOrDeleted(uid))
            return false;
        if (HasComp<FireControllableComponent>(uid))
            return true;
        var xform = Transform(uid);
        return xform.GridUid is { } grid && xform.ParentUid == grid;
    }

    private void OnHullHit(ref WGCrewHullHitEvent args)
    {
        ReportDockedAttack(args.Grid, args.AttackerGrid);
        if (Excuse(args.Grid, args.AttackerGrid))
            return;
        ReportAttack(args.Grid, args.AttackerGrid, gunfire: true);
    }

    /// <summary>How many stray hits a ship lets a friendly vessel land inside the window before it is an attack.</summary>
    public const int StrayHits = 6;

    /// <summary>How many stray hits a player vessel of the crew's own faction may land inside the window: a great many.</summary>
    public const int OwnFactionStrayHits = 40;
    private static readonly TimeSpan StrayWindow = TimeSpan.FromSeconds(30);

    /// <summary>Hits closer together than this are one burst or one shell, and count once.</summary>
    private static readonly TimeSpan StraySpacing = TimeSpan.FromSeconds(0.5);

    private readonly Dictionary<(EntityUid Grid, EntityUid Attacker), (TimeSpan First, TimeSpan Last, int Count)> _strays = new();
    private readonly List<(EntityUid Grid, EntityUid Attacker)> _staleStrays = new();

    /// <summary>Forgets stray counts whose window has closed or whose ship is gone; a closed window counts afresh anyway.</summary>
    private void PruneStrays(TimeSpan now)
    {
        if (_strays.Count == 0)
            return;

        _staleStrays.Clear();
        foreach (var (key, strays) in _strays)
        {
            if (now - strays.First > StrayWindow || TerminatingOrDeleted(key.Grid) || TerminatingOrDeleted(key.Attacker))
                _staleStrays.Add(key);
        }

        foreach (var key in _staleStrays)
            _strays.Remove(key);
    }

    /// <summary>
    /// Says whether a ship weapon hit is let pass. Fire from a vessel fighting on the ship's side, by alliance or by
    /// whom it has been shooting, is forgiven outright, whatever its colours: in a melee nobody's aim is clean. A
    /// vessel of the ship's own faction is allowed a few stray shots, and more than <see cref="StrayHits"/> inside the
    /// window are not an accident; a profile with its own <see cref="WGCrewProfilePrototype.StrayHits"/> allows that
    /// many to any vessel no NPC crew flies. A player vessel of the ship's faction is allowed
    /// <see cref="OwnFactionStrayHits"/>. Once a vessel is taken for an attacker nothing more of its fire is excused.
    /// </summary>
    private bool Excuse(EntityUid grid, EntityUid attacker)
    {
        if (OwnKind(grid, attacker))
            return true;
        if (KnownAttacker(grid, attacker))
            return false;
        if (Friend(grid, attacker) || Unmeant(grid, attacker))
            return true;
        if (StrayLimit(grid, attacker) is not { } limit)
            return false;

        var now = _timing.CurTime;
        var key = (grid, attacker);
        if (!_strays.TryGetValue(key, out var strays) || now - strays.First > StrayWindow)
            strays = (now, TimeSpan.MinValue, 0);
        if (strays.Count == 0 || now - strays.Last >= StraySpacing)
            strays = (strays.First, now, strays.Count + 1);

        _strays[key] = strays;
        return strays.Count <= limit;
    }

    /// <summary>Whether a vessel's recent fire on a ship is being let pass: a friend's, or a few strays from its own side.</summary>
    public bool IsExcused(EntityUid grid, EntityUid attacker)
    {
        if (OwnKind(grid, attacker))
            return true;
        if (KnownAttacker(grid, attacker))
            return false;
        if (Friend(grid, attacker) || Unmeant(grid, attacker))
            return true;

        return StrayLimit(grid, attacker) is { } limit
               && (!_strays.TryGetValue((grid, attacker), out var strays) || _timing.CurTime - strays.First > StrayWindow
                   || strays.Count <= limit);
    }

    /// <summary>
    /// How many stray hits a ship lets a vessel land inside the window, or null for none: its profile's own allowance
    /// for a vessel no NPC crew flies, else <see cref="StrayHits"/> for one of its own faction.
    /// </summary>
    private int? StrayLimit(EntityUid grid, EntityUid attacker)
    {
        if (_spared.Spared(grid, attacker))
            return OwnFactionStrayHits;
        if (TryComp<WGCrewShipProfileComponent>(grid, out var own) && _prototypes.TryIndex(own.Profile, out var profile)
            && profile.StrayHits is { } allowance && !HasComp<WGCrewShipProfileComponent>(attacker))
            return SameFaction(grid, attacker) ? Math.Max(allowance, StrayHits) : allowance;

        return SameFaction(grid, attacker) ? StrayHits : null;
    }

    /// <summary>How long an answer to <see cref="NpcFlown"/> holds before the ship's people are counted again.</summary>
    private static readonly TimeSpan NpcFlownLifetime = TimeSpan.FromSeconds(1);

    private readonly Dictionary<EntityUid, (TimeSpan Until, bool Flown)> _npcFlown = new();

    /// <summary>
    /// Whether a vessel's fire on a ship can only be an accident: an NPC crew with no player aboard hitting its own
    /// faction, its formation or a ship with <see cref="WGCrewTruceComponent"/>, unless the crew was ordered onto that
    /// ship or counts it a hostile.
    /// </summary>
    public bool Unmeant(EntityUid grid, EntityUid attacker)
    {
        if (grid == attacker || HasComp<WGCrewSeizedHullComponent>(grid) || HasComp<WGCrewSeizedHullComponent>(attacker))
            return false;

        if (!SameFaction(grid, attacker) && !_escorts.AreInFormation(grid, attacker)
            && !HasComp<WGCrewTruceComponent>(grid) && !HasComp<WGCrewTruceComponent>(attacker))
            return false;

        return NpcFlown(attacker) && !_orders.HasAttackOrder(attacker, grid) && !Hunts(attacker, grid);
    }

    /// <summary>Whether any crew of a ship counts a vessel a hostile right now: for its fire, as a zone's intruder or as a hostile docker.</summary>
    private bool Hunts(EntityUid ship, EntityUid target)
    {
        var now = _timing.CurTime;
        foreach (var (key, alert) in _alerts)
        {
            if (key.Grid != ship)
                continue;
            if (alert.Vessels.TryGetValue(target, out var until) && now < until)
                return true;
            if (alert.DockingVessels.Contains(target)
                && EntityManager.System<WGCrewSecuritySystem>().IsHostileDockingTarget(key.Grid, key.Group, target))
                return true;
        }

        return false;
    }

    /// <summary>Whether a living NPC crew calls a ship home and no living player is aboard, so nothing it does is a player's doing.</summary>
    public bool NpcFlown(EntityUid ship)
    {
        var now = _timing.CurTime;
        if (_npcFlown.TryGetValue(ship, out var known) && now < known.Until)
            return known.Flown;

        if (_npcFlown.Count > 512)
            _npcFlown.Clear();

        var flown = CountNpcFlown(ship);
        _npcFlown[ship] = (now + NpcFlownLifetime, flown);
        return flown;
    }

    /// <summary>Counts a ship's people for <see cref="NpcFlown"/>: any living player aboard rules it out.</summary>
    private bool CountNpcFlown(EntityUid ship)
    {
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var player, out _, out var xform))
        {
            if (xform.GridUid == ship && !HasComp<Content.Shared.Ghost.GhostComponent>(player) && !_mobState.IsDead(player))
                return false;
        }

        var crews = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crews.MoveNext(out var uid, out var crew, out var xform))
        {
            if ((crew.Post?.EntityId ?? xform.GridUid) == ship && _mobState.IsAlive(uid) && !HasComp<ActorComponent>(uid))
                return true;
        }

        return false;
    }

    /// <summary>Whether two ships fly under one crew profile that never turns on its own, whatever fire passes between them.</summary>
    public bool OwnKind(EntityUid first, EntityUid second)
    {
        return TryComp<WGCrewShipProfileComponent>(first, out var own) && TryComp<WGCrewShipProfileComponent>(second, out var other)
            && own.Profile == other.Profile && _prototypes.TryIndex(own.Profile, out var profile) && profile.ForgivesOwn
            && !HasComp<WGCrewSeizedHullComponent>(first) && !HasComp<WGCrewSeizedHullComponent>(second);
    }

    /// <summary>
    /// Whether two ships are on one side by their colours or their orders: one faction's companies, one formation, or
    /// one profile that never turns on its own. What passes between them in a fight makes no difference.
    /// </summary>
    public bool OwnSide(EntityUid first, EntityUid second)
    {
        return OwnKind(first, second) || SameFaction(first, second) || _escorts.AreInFormation(first, second);
    }

    /// <summary>
    /// Whether a vessel is a ship's friend, as long as it hasn't turned on it: on its own side, vouched for by whoever
    /// knows them both, or under a truce with it.
    /// </summary>
    public bool IsFriendly(EntityUid grid, EntityUid vessel)
    {
        return OwnSide(grid, vessel) || Friend(grid, vessel) || Unmeant(grid, vessel);
    }

    /// <summary>Whether a crew is fighting a grid: by order, or as one that attacked it.</summary>
    public bool IsFighting(EntityUid grid, string group, EntityUid target)
    {
        return _orders.HasAttackOrder(grid, target) || IsHostileShip(grid, group, target);
    }

    /// <summary>Whether whoever knows the vessel, the encounter it is fighting in, vouches for it as the ship's friend.</summary>
    private bool Friend(EntityUid grid, EntityUid attacker)
    {
        var ev = new WGCrewFriendlyFireQueryEvent(grid, attacker);
        RaiseLocalEvent(ref ev);
        return ev.Friendly;
    }

    /// <summary>
    /// Whether two ships fly for the same faction: the same company, or two of one faction's companies. A seized
    /// hull flies for nobody.
    /// </summary>
    private bool SameFaction(EntityUid first, EntityUid second)
    {
        if (HasComp<WGCrewSeizedHullComponent>(first) || HasComp<WGCrewSeizedHullComponent>(second))
            return false;

        return WGCompanyFamily.Same(CompOrNull<Content.Shared._Mono.Company.CompanyComponent>(first)?.CompanyName,
            CompOrNull<Content.Shared._Mono.Company.CompanyComponent>(second)?.CompanyName);
    }

    /// <summary>Whether any crew of a ship already counts a vessel among its attackers.</summary>
    private bool KnownAttacker(EntityUid grid, EntityUid attacker)
    {
        var now = _timing.CurTime;
        foreach (var (key, alert) in _alerts)
        {
            if (key.Grid == grid && !alert.Zone.Contains(attacker) && alert.Vessels.TryGetValue(attacker, out var until) && now < until)
                return true;
        }

        return false;
    }

    private void OnShieldHit(ref WGShipShieldAttackedEvent args)
    {
        // A handheld shot at a shield is not its grid's attack; only ship weapons and free-flying mechs raise ship alerts.
        if (!IsShipWeapon(args.Weapon) && !IsFreeMech(args.AttackerGrid))
            return;
        if ((args.Weapon ?? args.Shooter) is { } source
            && EntityManager.System<WGCrewFriendlyFireSystem>().Protected(source, args.Grid))
            return;
        ReportDockedAttack(args.Grid, args.AttackerGrid);
        if (Excuse(args.Grid, args.AttackerGrid))
            return;
        ReportAttack(args.Grid, args.AttackerGrid, gunfire: true);
    }

    private void ReportAttack(EntityUid grid, EntityUid attacker, string? group = null, bool gunfire = false,
        Func<EntityUid, string, bool>? heeds = null)
    {
        if (grid == attacker || !HasComp<MapGridComponent>(grid) || !IsVessel(attacker)
            || Transform(grid).MapID != Transform(attacker).MapID)
            return;
        // An attack shows a cloaked ship to every crew for a while.
        _stealth.RevealShip(attacker);
        // Grids without crew, escorts or battlegroups have nobody to alert.
        if (group == null && !_escorts.IsInvolved(grid))
            return;
        var formation = _escorts.GetFormation(grid);
        // A formation partner that fires on this ship becomes hostile to the victim's own crews only.
        var partner = formation.Contains(attacker);
        var recipients = new HashSet<(EntityUid Grid, string Group)>();
        if (group != null)
            recipients.Add((grid, group));
        var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var transform))
        {
            if ((crew.Post?.EntityId ?? transform.GridUid) is { } home && (partner ? home == grid : formation.Contains(home))
                && _mobState.IsAlive(uid) && !HasComp<ActorComponent>(uid))
                recipients.Add((home, crew.Group));
        }
        // Snapshot every recipient before captains change their flight orders in response.
        foreach (var recipient in recipients)
        {
            if (heeds == null || heeds(recipient.Grid, recipient.Group) && !OwnSide(recipient.Grid, attacker))
                AlertShip(recipient.Grid, recipient.Group, attacker, gunfire: gunfire);
        }
    }

    /// <summary>Reports a hull taken from a crew's own side as an attacker that has opened fire, whatever its colours.</summary>
    public void ReportHijack(EntityUid grid, string group, EntityUid hull) => ReportAttack(grid, hull, group, gunfire: true);

    /// <summary>Reports an explicit vessel threat to a crew and every ship in its escort formation.</summary>
    public void ReportShipThreat(EntityUid grid, string group, EntityUid attacker) => ReportAttack(grid, attacker, group);

    /// <summary>
    /// Passes an outsider's call to arms against a vessel, such as a Lattice anchor's, to a crew and its formation.
    /// No ship on the vessel's own side heeds it (<see cref="OwnSide"/>), nor any crew the caller's own check,
    /// <paramref name="heeds"/>, rules out: each ship of the formation is asked for itself.
    /// </summary>
    public void ReportCall(EntityUid grid, string group, EntityUid target, Func<EntityUid, string, bool>? heeds = null)
    {
        ReportAttack(grid, target, group, heeds: heeds ?? ((_, _) => true));
    }

    /// <summary>
    /// Reports a drydock breaking a ship up as an attack on it by the breaker's vessel, never excused as stray fire
    /// whatever its colours, and by the breaker in person: every crew of the ship's formation turns hostile to them.
    /// </summary>
    public void ReportBreaking(EntityUid grid, EntityUid? vessel, EntityUid? breaker)
    {
        if (vessel is { } attacker && !TerminatingOrDeleted(attacker))
            ReportAttack(grid, attacker, gunfire: true);

        if (breaker is not { } mob || TerminatingOrDeleted(mob) || !HasComp<MapGridComponent>(grid))
            return;

        var formation = _escorts.GetFormation(grid);
        var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var transform))
        {
            if ((crew.Post?.EntityId ?? transform.GridUid) is { } home && formation.Contains(home) && uid != mob
                && _mobState.IsAlive(uid) && !HasComp<ActorComponent>(uid))
                _aggro.Claim(uid, mob, BreakingAggro);
        }
    }

    /// <summary>
    /// Reports a vessel's ship-weapon fire that came at a ship, hit or miss, as an attack. False while it is let pass
    /// as stray shots from the ship's own side.
    /// </summary>
    public bool ReportIncomingFire(EntityUid grid, string group, EntityUid attacker)
    {
        if (Excuse(grid, attacker))
            return false;

        ReportAttack(grid, attacker, group, gunfire: true);
        return true;
    }

    /// <summary>Whether any crew of a ship counts a vessel among its attackers, from its fire and not a zone report alone.</summary>
    public bool IsAttacker(EntityUid grid, EntityUid attacker) => KnownAttacker(grid, attacker);

    /// <summary>
    /// Reports an intruder in a patrol zone as a threat to answer. Unlike an attack it raises no mayday, and a real
    /// attack by the same ship later still does.
    /// </summary>
    public void ReportZoneThreat(EntityUid grid, string group, EntityUid intruder)
    {
        _zoneReport = true;
        try
        {
            ReportAttack(grid, intruder, group);
        }
        finally
        {
            _zoneReport = false;
        }
    }

    /// <summary>
    /// Ends a patrol zone's report of a vessel that has left the zone: a vessel known only from the report is no
    /// longer a target of the ship's crews or its formation's. A vessel that has fired on them is still answered.
    /// </summary>
    public void EndZoneThreat(EntityUid grid, EntityUid intruder)
    {
        var formation = _escorts.GetFormation(grid);
        foreach (var (key, alert) in _alerts)
        {
            if (!formation.Contains(key.Grid) || !alert.Zone.Remove(intruder))
                continue;

            alert.Vessels.Remove(intruder);
            alert.Fired.Remove(intruder);
        }
    }

    private bool _zoneEngage;

    /// <summary>True while a zone report is of a vessel in the attack zone: the ship turns to fight it.</summary>
    public bool InZoneEngagement => _zoneEngage;

    /// <summary>
    /// Reports an intruder that has come inside a ship's attack zone. Still no mayday, but the ship is told of it
    /// anew, whatever it knew from the warning zone, so its captain turns to fight.
    /// </summary>
    public void ReportZoneEngagement(EntityUid grid, string group, EntityUid intruder)
    {
        ReportZoneThreat(grid, group, intruder);
        if (TerminatingOrDeleted(grid) || TerminatingOrDeleted(intruder))
            return;

        _zoneReport = true;
        _zoneEngage = true;
        try
        {
            var ev = new WGCrewAlertEvent(grid, group, new[] { intruder });
            RaiseLocalEvent(grid, ref ev, true);
        }
        finally
        {
            _zoneReport = false;
            _zoneEngage = false;
        }
    }

    /// <summary>How long a ship's guns keep firing wide of a vessel after its last warning.</summary>
    private static readonly TimeSpan WarningShotTime = TimeSpan.FromSeconds(75);

    private readonly Dictionary<(EntityUid Grid, EntityUid Target), TimeSpan> _warningShots = new();

    /// <summary>Has a ship's gunners fire warning shots wide of an intruder in its zone, not at it.</summary>
    public void ReportZoneWarning(EntityUid grid, string group, EntityUid intruder)
    {
        _warningShots[(grid, intruder)] = _timing.CurTime + WarningShotTime;
        ReportZoneThreat(grid, group, intruder);
    }

    /// <summary>Ends the warning shots: the guns are either done with the vessel or now fire at it.</summary>
    public void EndZoneWarning(EntityUid grid, EntityUid intruder)
    {
        _warningShots.Remove((grid, intruder));
    }

    /// <summary>Whether a warning-shot order on a vessel is still on record, lapsed or not.</summary>
    public bool HasZoneWarning(EntityUid grid, EntityUid intruder)
    {
        return _warningShots.ContainsKey((grid, intruder));
    }

    /// <summary>Whether a ship's guns are only to fire wide of a vessel.</summary>
    public bool IsWarningShot(EntityUid grid, EntityUid target)
    {
        if (!_warningShots.TryGetValue((grid, target), out var until))
            return false;
        if (_timing.CurTime < until && !TerminatingOrDeleted(grid) && !TerminatingOrDeleted(target))
            return true;

        _warningShots.Remove((grid, target));
        return false;
    }

    /// <summary>Ends every alert a crew aboard a ship holds, as when it surrenders.</summary>
    public void StandDown(EntityUid grid, string group)
    {
        if (_alerts.TryGetValue((grid, group), out var alert))
            Clear((grid, group), alert);
    }

    /// <summary>Raises a local docking alert without treating a changeable security policy as incoming fire.</summary>
    public void ReportDockingThreat(EntityUid grid, string group, EntityUid visitor) => AlertShip(grid, group, visitor, false);

    private void AlertShip(EntityUid grid, string group, EntityUid attacker, bool retaliation = true, bool gunfire = false)
    {
        if (grid == attacker || !HasComp<MapGridComponent>(grid) || !IsVessel(attacker)
            || Transform(grid).MapID != Transform(attacker).MapID)
            return;
        // A crew that surrendered raises no alarm, whoever fires on it.
        if (HasComp<WGCrewSurrenderedComponent>(grid))
            return;
        // Only its own gunfire, past the stray allowance, turns a crew on a player vessel of its faction.
        if (!gunfire && _spared.Spared(grid, attacker))
            return;
        var key = (grid, group);
        if (!_alerts.TryGetValue(key, out var alert))
            _alerts[key] = alert = new Alert();
        var now = _timing.CurTime;
        alert.LastTarget = now;
        alert.ExternalUntil = now + Decay;
        if (retaliation)
        {
            var live = alert.Vessels.TryGetValue(attacker, out var until) && now < until;
            // A vessel known only from a zone report is news again once it really attacks.
            var known = live && (_zoneReport || !alert.Zone.Contains(attacker));
            alert.Vessels[attacker] = now + Decay;
            if (!_zoneReport)
                alert.AttackAt[attacker] = now;
            if (gunfire)
                alert.Fired[attacker] = now + Decay;
            if (!_zoneReport)
                alert.Zone.Remove(attacker);
            else if (!live)
                alert.Zone.Add(attacker);
            // A known attacker only extends its window.
            if (known)
                return;
        }
        else
            alert.DockingVessels.Add(attacker);
        var ev = new WGCrewAlertEvent(grid, group, new[] { attacker });
        RaiseLocalEvent(grid, ref ev, true);
    }

    /// <summary>A crewman's senses learned of a hostile: noted for the next update, as the sense pass is still running.</summary>
    private void OnGroupContact(ref MobGroupContactEvent args)
    {
        // A crew with no group name groups by faction, so the crewman, not the key, says whose alert it is.
        if (HasComp<WGCrewComponent>(args.Mob))
            _contacts.Add((args.Mob, args.Hostile));
    }

    /// <summary>
    /// Adds each hostile aboard a crewman newly knows to its crew's alert, and announces the ones the crew had not
    /// announced yet. Only an on-sight crewman aboard its own ship, who shares alerts, alerts its crew.
    /// </summary>
    private void TakeContacts(TimeSpan now)
    {
        _fresh.Clear();
        foreach (var (uid, hostile) in _contacts)
        {
            if (uid == hostile || !TryComp<WGCrewComponent>(uid, out var crew) || !crew.ShareAlerts
                || _crew.GetEngagement(uid) != MobEngagement.OnSight
                || !TryComp<HTNComponent>(uid, out var htn) || !htn.Enabled
                || !_mobState.IsAlive(uid) || HasComp<ActorComponent>(uid)
                || Transform(uid).GridUid is not { } grid || _crew.HomeGrid(uid, crew) != grid
                || !ValidTarget(hostile, grid))
                continue;

            var key = (grid, crew.Group);
            if (!_alerts.TryGetValue(key, out var alert))
                _alerts[key] = alert = new Alert();

            alert.Known.Add(hostile);
            if (!string.IsNullOrEmpty(crew.Group))
                _senses.TrackContact(new MobGroupKey(grid, WGCrewNumobSystem.GroupPrefix + crew.Group), hostile);
            alert.LastTarget = now;
            if (!alert.Announced.Add(hostile))
                continue;

            if (!_fresh.TryGetValue(key, out var fresh))
                _fresh[key] = fresh = new List<EntityUid>();
            fresh.Add(hostile);
        }

        _contacts.Clear();
        foreach (var (key, fresh) in _fresh)
        {
            var ev = new WGCrewAlertEvent(key.Grid, key.Group, fresh.ToArray());
            RaiseLocalEvent(key.Grid, ref ev, true);
        }
    }

    private void OnContactLost(ref MobGroupContactLostEvent args)
    {
        const string prefix = WGCrewNumobSystem.GroupPrefix;
        if (args.Group.Name.StartsWith(prefix, StringComparison.Ordinal)
            && _alerts.TryGetValue((args.Group.Grid, args.Group.Name[prefix.Length..]), out var alert))
            alert.Known.Remove(args.Hostile);
    }

    private bool StillKnown((EntityUid Grid, string Group) key, EntityUid hostile)
    {
        // Named groups receive loss events. Unnamed crews fall back to their home grid.
        if (!string.IsNullOrEmpty(key.Group))
            return true;

        var query = EntityQueryEnumerator<WGCrewComponent>();
        while (query.MoveNext(out var uid, out var crew))
        {
            if (string.IsNullOrEmpty(crew.Group) && _crew.HomeGrid(uid, crew) == key.Grid && _mobState.IsAlive(uid)
                && _senses.GetKnown(uid, hostile) != null)
                return true;
        }

        return false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (_contacts.Count > 0)
            TakeContacts(now);

        if (now < _nextPoll)
            return;

        _nextPoll = now + TimeSpan.FromSeconds(1);
        PruneStrays(now);
        foreach (var (key, alert) in _alerts.ToArray())
        {
            _expired.Clear();
            foreach (var (ship, until) in alert.Vessels)
            {
                if (now >= until || TerminatingOrDeleted(ship))
                    _expired.Add(ship);
            }
            foreach (var ship in _expired)
            {
                alert.Vessels.Remove(ship);
                alert.Zone.Remove(ship);
                alert.Fired.Remove(ship);
                alert.AttackAt.Remove(ship);
            }
            alert.DockingVessels.RemoveWhere(ship => TerminatingOrDeleted(ship));

            alert.Known.RemoveWhere(target => !ValidTarget(target, key.Grid) || !StillKnown(key, target));
            alert.Announced.RemoveWhere(target => !ValidTarget(target, key.Grid));
            if (alert.Known.Count > 0)
                alert.LastTarget = now;
            else if (now >= alert.LastTarget + Decay && now >= alert.ExternalUntil)
                Clear(key, alert);
        }
    }

    /// <summary>Only living targets still aboard the alerted ship count.</summary>
    private bool ValidTarget(EntityUid target, EntityUid grid)
    {
        return !TerminatingOrDeleted(target) && _mobState.IsAlive(target)
               && TryComp(target, out TransformComponent? xform) && xform.GridUid == grid;
    }

    /// <summary>Ends one ship's alert and broadcasts one all-clear for that group.</summary>
    private void Clear((EntityUid Grid, string Group) key, Alert alert)
    {
        _alerts.Remove(key);
        if (TerminatingOrDeleted(key.Grid))
            return;
        var ev = new WGCrewAlertClearedEvent(key.Grid, key.Group);
        RaiseLocalEvent(key.Grid, ref ev, true);
    }

    /// <summary>One crew's alert aboard one ship.</summary>
    private sealed class Alert
    {
        public TimeSpan LastTarget;
        public TimeSpan ExternalUntil;
        /// <summary>Each attacking vessel and when its attack window closes.</summary>
        public readonly Dictionary<EntityUid, TimeSpan> Vessels = new();
        /// <summary>When each vessel last attacked outside a patrol-zone report.</summary>
        public readonly Dictionary<EntityUid, TimeSpan> AttackAt = new();
        /// <summary>The attacking vessels known only from a patrol zone report, not from a hit.</summary>
        public readonly HashSet<EntityUid> Zone = new();
        /// <summary>The vessels that fired ship weapons on the ship, and when that fire's window closes.</summary>
        public readonly Dictionary<EntityUid, TimeSpan> Fired = new();
        public readonly HashSet<EntityUid> DockingVessels = new();
        /// <summary>The living hostiles aboard a crewman of the crew still knows; read only by queries.</summary>
        public readonly HashSet<EntityUid> Known = new();
        /// <summary>The hostiles an alert event has already been raised for, so each is announced once.</summary>
        public readonly HashSet<EntityUid> Announced = new();
    }
}
