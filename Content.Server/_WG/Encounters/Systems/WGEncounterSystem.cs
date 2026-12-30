using System.Linq;
using Content.Server._WG.Administration.Systems;
using Content.Server._WG.BattleLoad;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.NpcDialogue;
using Content.Server._WG.NpcDialogue.Systems;
using Content.Server.Chat.Systems;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Server.StationEvents.Events;
using Content.Server.Worldgen.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.Newbie;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Encounters.Systems;

/// <summary>
/// Runs encounters: spawns each prototype's ships, loads their cargo, crews them and gives them their orders
/// through the NpcCrew module, decides when the encounter is over and removes its ships once players have left them.
/// </summary>
public sealed partial class WGEncounterSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private AdminVesselSpawnSystem _vessels = default!;
    [Dependency] private WGEncounterSchedulerSystem _scheduler = default!;
    [Dependency] private WGCrewSetupSystem _setup = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;
    [Dependency] private WGCrewObjectiveSystem _objectives = default!;
    [Dependency] private WGCrewStealthSystem _stealth = default!;
    [Dependency] private WGCrewPlannerSystem _planner = default!;
    [Dependency] private WGCrewShipStatusSystem _status = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;
    [Dependency] private GridPowerSystem _power = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private Content.Server.Shuttles.Systems.DockingSystem _docking = default!;
    [Dependency] private Content.Server.Shuttles.Systems.ShuttleSystem _shuttles = default!;
    [Dependency] private LinkedLifecycleGridSystem _lifecycle = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private WGNpcRadioSystem _npcRadio = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private NPCRetaliationSystem _retaliation = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private WGPirateRetrofitSystem _retrofit = default!;
    [Dependency] private WGBattleHeatSystem _battleHeat = default!;
    [Dependency] private WGNewbieSystem _newbies = default!;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    /// <summary>How long after its orders are flown a transient encounter jumps out.</summary>
    private static readonly TimeSpan JumpDelay = TimeSpan.FromSeconds(20);

    private static readonly ProtoId<RadioChannelPrototype> AnnounceChannel = "Common";

    /// <summary>How long a ship must be without thrust, and out of any fight, before it calls for help.</summary>
    private static readonly TimeSpan AdriftDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DistressRepeat = TimeSpan.FromMinutes(5);

    /// <summary>How often a living crew top up their ship's batteries. Encounter ships don't burn fuel.</summary>
    private static readonly TimeSpan PowerInterval = TimeSpan.FromMinutes(2);

    /// <summary>How long a hull stays after a drydock last broke part of it.</summary>
    private static readonly TimeSpan HulkLinger = TimeSpan.FromSeconds(300);

    /// <summary>How often a persistent ship's fuel stores are checked.</summary>
    private static readonly TimeSpan StockInterval = TimeSpan.FromMinutes(5);

    private TimeSpan _nextPoll;
    private TimeSpan _heldAt;
    private float _cleanupRange;
    private TimeSpan _cleanupDelay;
    private TimeSpan _cleanupLinger;
    private TimeSpan _cleanupGrace;
    private TimeSpan _combatGrace;
    private readonly List<MapCoordinates> _players = new();
    private readonly HashSet<EntityUid> _playerGrids = new();
    private readonly List<Entity<WGEncounterComponent>> _running = new();

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, EncountersCVars.CleanupRange, value => _cleanupRange = value, true);
        Subs.CVar(_config, EncountersCVars.CleanupDelay, value => _cleanupDelay = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_config, EncountersCVars.CleanupLinger, value => _cleanupLinger = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_config, EncountersCVars.CleanupGrace, value => _cleanupGrace = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_config, EncountersCVars.CombatGrace, value => _combatGrace = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_config, EncountersCVars.WreckRange, value => _wreckRange = value, true);
        SubscribeLocalEvent<WGCrewAlertEvent>(OnCrewAlert);
        // Before the damage lands: Wolfmed routes a body's damage through its parts, and the body's own
        // DamageChangedEvent then has no origin.
        SubscribeLocalEvent<WGEncounterPassengerComponent, BeforeDamageChangedEvent>(OnPassengerDamaged,
            before: [typeof(Content.Shared._Onyx.Wounds.WoundDamageRoutingSystem)]);
        InitializeExtort();
        InitializeSimulation();
    }

    /// <summary>A hidden encounter shows itself once one of its crews raises the alarm.</summary>
    private void OnCrewAlert(ref WGCrewAlertEvent args)
    {
        // A patrol zone's warning is not an attack: it reveals nothing and calls for no help.
        if (_alerts.InZoneReport || !TryComp<WGEncounterGridComponent>(args.Grid, out var marker))
            return;

        Reveal(marker.Encounter);
        if (TryComp<WGEncounterComponent>(marker.Encounter, out var encounter) && encounter.Ships.TryGetValue(marker.Key, out var ship))
        {
            ship.LastFought = _timing.CurTime;
            // A ship lying in wait that is found and fired on shows itself.
            Unmask(ship);
            CallForHelp(encounter, ship);
        }
    }

    /// <summary>A passenger attacked by someone outside the crew: the ship calls for help and its guards turn on the attacker.</summary>
    private void OnPassengerDamaged(Entity<WGEncounterPassengerComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !args.Damage.AnyPositive() || args.Origin is not { } source)
            return;

        // A beam names the gun as its origin; the attacker is whoever holds it.
        var origin = _crew.Wielder(source);
        if (origin == ent.Owner || TerminatingOrDeleted(origin)
            || !TryComp<WGEncounterComponent>(ent.Comp.Encounter, out var encounter)
            || !encounter.Ships.TryGetValue(ent.Comp.Key, out var ship)
            || TryComp<WGCrewComponent>(origin, out var attacker) && attacker.Group == ship.Group)
            return;

        Reveal((ent.Comp.Encounter, encounter));
        CallForHelp(encounter, ship);
        if (HasComp<MobStateComponent>(origin))
            Defend(ship, origin);
    }

    /// <summary>Whoever attacks a passenger is the crew's attacker: its fighters take him on and its cowards take shelter.</summary>
    private void Defend(WGEncounterShipState ship, EntityUid attacker)
    {
        _crew.AnswerAttack(ship.Grid, ship.Group, attacker);
    }

    /// <summary>
    /// A ship that calls for help radios when it or its passengers are attacked, at most every few minutes. Most
    /// crews have no radio officer to do it, so the ship does, unless one already has.
    /// </summary>
    private void CallForHelp(WGEncounterComponent encounter, WGEncounterShipState ship)
    {
        var now = _timing.CurTime;
        if (!ship.Distress || encounter.Resolution != null || now < ship.NextAttackCall
            || TerminatingOrDeleted(ship.Grid) || !ship.Passengers && MaydaySent(ship))
            return;

        var position = _transform.GetMapCoordinates(ship.Grid).Position;
        if (!TrySay(ship, HelpChannel(ship), Loc.GetString("wg-encounter-distress-attacked",
                ("name", MetaData(ship.Grid).EntityName), ("x", (int) position.X), ("y", (int) position.Y))))
            return;

        ship.NextAttackCall = now + AttackCallRepeat;
        encounter.Category = WGEncounterCategory.Distress;
    }

    private static readonly TimeSpan AttackCallRepeat = TimeSpan.FromMinutes(3);

    /// <summary>Where a ship calls for help: its faction's channel if its company has one, else the common one.</summary>
    private ProtoId<RadioChannelPrototype> HelpChannel(WGEncounterShipState ship)
    {
        var company = CompOrNull<Content.Shared._Mono.Company.CompanyComponent>(ship.Grid)?.CompanyName;
        return WGCrewCommsSystem.FactionChannel(company) ?? AnnounceChannel.Id;
    }

    /// <summary>Whether the ship's own radio officer has already put its mayday on the air.</summary>
    private bool MaydaySent(WGEncounterShipState ship)
    {
        var operators = EntityQueryEnumerator<WGRadioOperatorComponent, WGCrewComponent>();
        while (operators.MoveNext(out var uid, out var radio, out var member))
        {
            if (member.Group == ship.Group && radio.MaydaySent && _mobs.IsAlive(uid))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Puts a hidden encounter on the sector markers and lets it make its announcement. One with a stealth ship stays
    /// hidden unless <paramref name="force"/> is set.
    /// </summary>
    public void Reveal(Entity<WGEncounterComponent?> encounter, bool force = false)
    {
        if (!Resolve(encounter, ref encounter.Comp, false) || !encounter.Comp.Hidden)
            return;

        if (!force && encounter.Comp.Ships.Values.Any(ship => ship.Stealth))
            return;

        encounter.Comp.Hidden = false;
        if (encounter.Comp.Resolution == null)
            Announce(encounter.Comp);
    }

    private void Announce(WGEncounterComponent encounter)
    {
        if (encounter.Announcement is not { } text)
            return;

        encounter.Announcement = null;
        // Only the announcing ship speaks for the encounter: another, such as the pirate it names, never does.
        if (encounter.AnnounceOnRadio && encounter.Ships.TryGetValue(encounter.Announcer, out var announcer)
            && TrySay(announcer, AnnounceChannel, text))
            return;

        _chat.DispatchGlobalAnnouncement(text, encounter.AnnouncementSender, announcementSound: encounter.AnnouncementSound,
            colorOverride: encounter.AnnouncementColor);
    }

    /// <summary>
    /// Has someone aboard say something on a channel for the ship: its radio officer, else its captain, else its
    /// pilot, else any living crewman. False if nobody is left to, or the radio budget dropped the line. With
    /// <paramref name="near"/> the line is heard only around the ship and that vessel.
    /// </summary>
    public bool TrySay(WGEncounterShipState ship, ProtoId<RadioChannelPrototype> channel, string text,
        EntityUid? near = null, WGNpcRadioPriority priority = WGNpcRadioPriority.Normal)
    {
        if (TerminatingOrDeleted(ship.Grid))
            return false;

        EntityUid? speaker = null;
        var rank = 0;
        var crew = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crew.MoveNext(out var uid, out var member, out var xform))
        {
            if (member.Group != ship.Group || xform.GridUid != ship.Grid || !_mobs.IsAlive(uid) || HasComp<ActorComponent>(uid))
                continue;

            var standing = member.Role == WGCrewRoles.RadioOperator ? 4
                : HasComp<WGRadioOperatorComponent>(uid) ? 3
                : member.Role == WGCrewRoles.Pilot ? 2
                : 1;
            if (standing <= rank)
                continue;

            rank = standing;
            speaker = uid;
        }

        if (speaker is not { } voice)
            return false;

        // Whoever makes the call is heard without a telecom server on the map, as a radio officer is.
        EnsureComp<TelecomExemptComponent>(voice);
        return _npcRadio.Send(voice, text, channel, priority, near);
    }

    /// <summary>
    /// Encounters that have not resolved yet and count against the storyteller's cap. A persistent one, such as
    /// the patrol that stays all round, does not.
    /// </summary>
    public int ActiveCount()
    {
        var count = 0;
        var query = EntityQueryEnumerator<WGEncounterComponent>();
        while (query.MoveNext(out _, out var encounter))
        {
            if (encounter.Resolution == null && !encounter.OffBudget)
                count++;
        }

        return count;
    }

    /// <summary>Freight runs that have not resolved yet, which count against their own cap.</summary>
    public int ActiveFreight()
    {
        var count = 0;
        var query = EntityQueryEnumerator<WGEncounterComponent>();
        while (query.MoveNext(out _, out var encounter))
        {
            if (encounter.Resolution == null && encounter.Freight)
                count++;
        }

        return count;
    }

    /// <summary>The summed cost of the encounters <see cref="ActiveCount"/> counts.</summary>
    public int ActiveCost()
    {
        var cost = 0;
        var query = EntityQueryEnumerator<WGEncounterComponent>();
        while (query.MoveNext(out _, out var encounter))
        {
            if (encounter.Resolution == null && !encounter.OffBudget)
                cost += encounter.Cost;
        }

        return cost;
    }

    /// <summary>Whether an encounter of this prototype has not resolved yet.</summary>
    public bool IsRunning(string prototype)
    {
        var query = EntityQueryEnumerator<WGEncounterComponent>();
        while (query.MoveNext(out _, out var encounter))
        {
            if (encounter.Resolution == null && encounter.Prototype.Id == prototype)
                return true;
        }

        return false;
    }

    /// <summary>A manifest picked at random, each as likely as <see cref="WGEncounterManifestWeightEvent"/> weighs it.</summary>
    private WGEncounterManifestPrototype? PickManifest(WGEncounterPrototype prototype, IReadOnlyList<EntityUid>? stops)
    {
        var weighed = new List<(WGEncounterManifestPrototype Manifest, float Weight)>();
        var total = 0f;
        foreach (var id in prototype.Manifests)
        {
            if (!_prototypes.TryIndex(id, out var manifest))
                continue;

            var ev = new WGEncounterManifestWeightEvent(manifest, stops ?? Array.Empty<EntityUid>(), 1f);
            RaiseLocalEvent(ref ev);
            var weight = MathF.Max(0f, ev.Weight);
            weighed.Add((manifest, weight));
            total += weight;
        }

        var roll = _random.NextFloat() * total;
        foreach (var (manifest, weight) in weighed)
        {
            roll -= weight;
            if (roll <= 0f)
                return manifest;
        }

        return weighed.LastOrDefault().Manifest;
    }

    /// <summary>
    /// Spawns an encounter with its origin at a point in space. <paramref name="stops"/> are the stations its
    /// placement chose: orders can aim at the first and last, and a route calls at each in turn. Fails, leaving
    /// nothing behind, when a ship cannot be loaded or crewed or its orders are invalid. A simulated ship is only built
    /// when a player comes near; one that cannot be built then is lost, with whatever was made of it. Ships that fly by
    /// tier take <paramref name="tier"/>, else the sector threat's, else tier 0. Orders aimed at the nearest player ship
    /// go for <paramref name="prey"/> instead while it lasts.
    /// </summary>
    public bool TrySpawn(WGEncounterPrototype prototype, MapCoordinates origin, out EntityUid encounter, EntityUid? spawner = null,
        IReadOnlyList<EntityUid>? stops = null, bool pinned = false, bool offBudget = false, int? tier = null, EntityUid? prey = null)
    {
        encounter = default;
        if (origin.MapId == MapId.Nullspace || prototype.Ships.Count == 0 || !_mapSystem.TryGetMap(origin.MapId, out var map))
            return false;

        // Nothing new flies into a big fight on its own; an admin's or a pinned one still does.
        if (spawner == null && !pinned && _battleHeat.IsHot(origin, prototype.StartRadius))
        {
            Log.Info($"Encounter {prototype.ID} not started: a battle is raging near {origin}.");
            return false;
        }

        // On the map itself: parented to a grid under the origin, it would go with that grid and orphan its ships.
        // Out of grid traversal too, or a ship loaded on top of it would pick it up as it flies off.
        var uid = SpawnAttachedTo(null, new EntityCoordinates(map.Value, origin.Position));
        Transform(uid).GridTraversal = false;
        var comp = AddComp<WGEncounterComponent>(uid);
        var designation = $"{(char) ('A' + _random.Next(26))}{(char) ('A' + _random.Next(26))}-{_random.Next(100, 1000)}";
        comp.Prototype = prototype.ID;
        comp.Name = Loc.GetString(prototype.Name, ("designation", designation));
        comp.Origin = origin;
        comp.Started = _timing.CurTime;
        comp.Expires = prototype.Duration > 0f && prototype.Lifetime == WGEncounterLifetime.Transient
            ? _timing.CurTime + TimeSpan.FromSeconds(prototype.Duration)
            : null;
        comp.Category = prototype.Category;
        comp.Icon = prototype.Icon;
        comp.Cost = prototype.Cost;
        comp.Lifetime = prototype.Lifetime;
        comp.OffBudget = prototype.Lifetime == WGEncounterLifetime.Persistent || prototype.Start == WGEncounterStart.RoundStart;
        comp.OffBudget |= offBudget || prototype.Freight;
        comp.Freight = prototype.Freight;
        comp.Blockades = prototype.Blockades;
        // A pinned encounter is the admin's to end: no clock, no slot under the cap, and its ships stay however it goes.
        comp.Pinned = pinned;
        if (comp.Pinned)
        {
            comp.Expires = null;
            comp.OffBudget = true;
        }
        comp.Hidden = prototype.Hidden;
        comp.AnnounceOnRadio = prototype.AnnounceOnRadio;
        comp.AnnouncementSound = prototype.AnnouncementSound;
        comp.AnnouncementColor = prototype.AnnouncementColor;
        comp.Announcer = prototype.Announcer ?? prototype.Ships[0].Key;
        comp.StartRadius = prototype.StartRadius;
        comp.Prey = prey;
        comp.Leash = prototype.Leash;
        if (stops != null)
            comp.Stops.AddRange(stops);
        _meta.SetEntityName(uid, comp.Name);
        comp.Tier = TierFor(prototype, tier);
        // A warrant on a captain names him on the board, so his ship is real from the start; one on a crew names the ship.
        comp.Simulated = _simulate && prototype.Bounty is not { Target: WGEncounterBountyTarget.Captain };
        comp.Threat = prototype.Threat ?? comp.Tier;

        var manifest = PickManifest(prototype, stops);
        comp.Manifest = manifest?.ID;
        foreach (var ship in prototype.Ships)
        {
            if (comp.Ships.ContainsKey(ship.Key) || !TrySpawnShip((uid, comp), ship, designation, manifest, spawner))
            {
                Log.Error($"Encounter {prototype.ID} could not spawn ship '{ship.Key}'.");
                Remove((uid, comp));
                return false;
            }
        }

        ApplySideColors(comp, prototype);
        comp.Begun = prototype.StartRadius <= 0f;
        if (comp.Begun && !IssueOrders(comp, prototype))
        {
            Remove((uid, comp));
            return false;
        }

        if (prototype.Announcement is { } announcement)
        {
            comp.Announcement = Loc.GetString(announcement,
                ("name", comp.Name),
                ("origin", PlaceName(comp.Stops.Count > 0 ? comp.Stops[0] : null)),
                ("destination", PlaceName(prototype.Route != null && comp.Stops.Count > 0 ? comp.Stops[0] : comp.Stops.Count > 0 ? comp.Stops[^1] : null)),
                ("stops", comp.Stops.Count),
                ("cargo", Loc.GetString(manifest?.Name ?? "wg-encounter-cargo-none")));
            comp.AnnouncementSender = prototype.AnnouncementSender is { } sender ? Loc.GetString(sender) : null;
            // A hidden encounter announces itself when it is revealed.
            if (!comp.Hidden)
                Announce(comp);
        }

        Log.Info($"Encounter {prototype.ID} started as {ToPrettyString(uid)} at {origin} with {comp.Ships.Count} ships and {comp.Stops.Count} stops.");
        encounter = uid;
        var ev = new WGEncounterStartedEvent(uid);
        RaiseLocalEvent(uid, ref ev, true);
        return true;
    }

    /// <summary>
    /// Gives every ship its queue: its route if it flies one, else its prototype's orders. A stranded ship gets its
    /// own once it is rescued.
    /// </summary>
    private bool IssueOrders(WGEncounterComponent comp, WGEncounterPrototype prototype)
    {
        foreach (var ship in prototype.Ships)
        {
            // An extorter flies its wander legs as its own roaming, not as orders that can be flown out.
            if (!comp.Ships.TryGetValue(ship.Key, out var state) || TerminatingOrDeleted(state.Grid) || IsStranded(state)
                || state.Extort != null || state.Abduct != null)
                continue;

            if (!IssueShipOrders(comp, prototype, ship, state))
            {
                Log.Error($"Encounter {prototype.ID} has invalid orders for ship '{ship.Key}'.");
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives one ship its queue. False if the orders are invalid; a ship with none to give is left without.</summary>
    private bool IssueShipOrders(WGEncounterComponent comp, WGEncounterPrototype prototype, WGEncounterShip ship,
        WGEncounterShipState state)
    {
        var queue = ship.FlyRoute && prototype.Route is { } route && comp.Stops.Count > 0
            ? BuildRoute(comp, route)
            : BuildQueue(comp, ship, state.Grid);
        if (queue.Count == 0)
            return true;

        if (!_objectives.SetQueue(state.Grid, state.Group, queue))
            return false;

        state.HasOrders = true;
        state.Flown = false;
        return true;
    }

    /// <summary>Gives one ship of a running encounter a new queue as its own orders; false if the encounter, ship or queue is invalid.</summary>
    public bool SetOrders(Entity<WGEncounterComponent?> encounter, string key, List<WGCrewObjective> queue)
    {
        if (!Resolve(encounter, ref encounter.Comp, false) || !encounter.Comp.Ships.TryGetValue(key, out var state)
            || TerminatingOrDeleted(state.Grid) || queue.Count == 0 || !_objectives.SetQueue(state.Grid, state.Group, queue))
            return false;

        state.HasOrders = true;
        state.Flown = false;
        return true;
    }

    private const int SprungLines = 3;

    /// <summary>
    /// Starts an encounter that waited for a player: its ships lying in wait show themselves and every ship gets its
    /// orders. False if its orders are invalid.
    /// </summary>
    private bool Begin(WGEncounterComponent encounter)
    {
        encounter.Begun = true;
        var sprung = false;
        foreach (var ship in encounter.Ships.Values)
        {
            sprung |= ship.Lurking;
            Unmask(ship);
        }

        // The bait drops the act as its friends show themselves.
        if (sprung && encounter.Ships.TryGetValue(encounter.Announcer, out var bait) && !bait.Lurking)
            TrySay(bait, AnnounceChannel, Loc.GetString($"wg-encounter-ambush-sprung-{_random.Next(1, SprungLines + 1)}"));

        if (!_prototypes.TryIndex(encounter.Prototype, out var prototype))
            return false;

        // It waited for a player; its time runs from now, not from when it was placed.
        if (encounter.Expires != null && prototype.Duration > 0f)
            encounter.Expires = _timing.CurTime + TimeSpan.FromSeconds(prototype.Duration);

        return IssueOrders(encounter, prototype);
    }

    /// <summary>
    /// Has a ship that serves visitors hold position for a while, as asked by a ship that hailed it. False if it has no
    /// orders to pause.
    /// </summary>
    public bool HoldPosition(WGEncounterShipState ship, TimeSpan duration)
    {
        if (!HoldsForVisitors(ship) || !ship.HasOrders || TerminatingOrDeleted(ship.Grid))
            return false;

        ship.HeldUntil = _timing.CurTime + duration;
        Serve(ship);
        return true;
    }

    /// <summary>Whether a ship waits for players aboard or docked with it before it flies on or jumps out.</summary>
    private static bool HoldsForVisitors(WGEncounterShipState ship)
    {
        return ship.Passengers || ship.Stranding != WGEncounterStranding.None;
    }

    /// <summary>Whether every ship ordered against "the nearest player ship" has one to go for.</summary>
    private bool HasPlayerTargets(WGEncounterComponent encounter)
    {
        if (!_prototypes.TryIndex(encounter.Prototype, out var prototype))
            return true;

        foreach (var ship in prototype.Ships)
        {
            if (!ship.Objectives.Any(objective => objective.Target == PlayerTarget)
                || !encounter.Ships.TryGetValue(ship.Key, out var state) || TerminatingOrDeleted(state.Grid))
                continue;

            if (PlayerPrey(encounter, state.Grid) == null)
                return false;
        }

        return true;
    }

    /// <summary>The player ship an encounter's orders against the nearest player ship go for: its own prey while it lasts, else the nearest crewed one.</summary>
    private EntityUid? PlayerPrey(WGEncounterComponent encounter, EntityUid grid)
    {
        return encounter.Prey is { } prey && !TerminatingOrDeleted(prey)
            ? prey
            : NearestCrewedShip(grid, MathF.Max(encounter.StartRadius * 2f, PlayerTargetRange));
    }

    /// <summary>Whether a living player is within a distance of any of the encounter's ships.</summary>
    private bool PlayerWithin(WGEncounterComponent encounter, float range)
    {
        foreach (var ship in encounter.Ships.Values)
        {
            if (TerminatingOrDeleted(ship.Grid))
                continue;

            var here = _transform.GetMapCoordinates(ship.Grid);
            foreach (var player in _players)
            {
                if (player.MapId == here.MapId && (player.Position - here.Position).LengthSquared() <= range * range)
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The orders a ship's prototype gives it. <paramref name="grid"/> is the ship's own, for @player; its wander legs
    /// are flown about <paramref name="around"/>, the encounter's origin if none.
    /// </summary>
    private List<WGCrewObjective> BuildQueue(WGEncounterComponent comp, WGEncounterShip ship, EntityUid grid,
        System.Numerics.Vector2? around = null)
    {
        var queue = new List<WGCrewObjective>();
        // Meandering: one random point after another around where it arrived.
        for (var leg = 0; leg < ship.Wander; leg++)
        {
            queue.Add(new WGCrewObjective
            {
                Kind = WGCrewObjectiveKind.GoTo,
                Position = (around ?? comp.Origin.Position) + _random.NextAngle().ToVec() * _random.NextFloat(ship.WanderRadius * 0.3f, ship.WanderRadius),
                Range = 200f,
            });
            if (ship.WanderPause > 0f)
                queue.Add(new WGCrewObjective { Kind = WGCrewObjectiveKind.Hold, Duration = ship.WanderPause });
        }

        foreach (var objective in ship.Objectives)
        {
            NetEntity? target = objective.Target switch
            {
                "@origin" => comp.Stops.Count > 0 ? GetNetEntity(comp.Stops[0]) : null,
                "@destination" => comp.Stops.Count > 0 ? GetNetEntity(comp.Stops[^1]) : null,
                PlayerTarget => PlayerPrey(comp, grid) is { } prey ? GetNetEntity(prey) : null,
                { } key when comp.Ships.TryGetValue(key, out var other) => GetNetEntity(other.Grid),
                _ => null,
            };
            // With no player ship about, a task aimed at one is left out rather than failing the encounter.
            if (objective.Target == PlayerTarget && target == null)
                continue;

            queue.Add(new WGCrewObjective
            {
                Kind = objective.Kind,
                Target = target,
                Position = comp.Origin.Position + objective.Offset,
                Range = objective.Range,
                Duration = objective.Duration,
            });
        }

        return queue;
    }

    /// <summary>A haul: dock at each stop, wait there, cast off, and after the last fly clear of it.</summary>
    private List<WGCrewObjective> BuildRoute(WGEncounterComponent comp, WGEncounterRoute route)
    {
        var queue = new List<WGCrewObjective>();
        foreach (var stop in comp.Stops)
        {
            queue.Add(new WGCrewObjective { Kind = WGCrewObjectiveKind.Dock, Target = GetNetEntity(stop) });
            queue.Add(new WGCrewObjective
            {
                Kind = WGCrewObjectiveKind.Hold,
                Duration = _random.NextFloat(route.DwellMin, MathF.Max(route.DwellMin, route.DwellMax)),
            });
            queue.Add(new WGCrewObjective { Kind = WGCrewObjectiveKind.Undock });
        }

        var last = _transform.GetMapCoordinates(comp.Stops[^1]).Position;
        queue.Add(new WGCrewObjective
        {
            Kind = WGCrewObjectiveKind.GoTo,
            Position = last + _random.NextAngle().ToVec() * route.ExitDistance,
            Range = 150f,
        });
        return queue;
    }

    /// <summary>The tier an encounter's ships fly at: the one given, else the sector threat's, else 0; none if no ship flies by tier.</summary>
    private int? TierFor(WGEncounterPrototype prototype, int? tier)
    {
        if (!prototype.Ships.Any(ship => ship.Tiers.Count > 0))
            return null;

        if (tier == null)
        {
            var ev = new WGEncounterThreatTierEvent(null);
            RaiseLocalEvent(ref ev);
            tier = ev.Tier;
        }

        return Math.Clamp(tier ?? 0, 0, WGEncounterThreat.MaxTier);
    }

    /// <summary>The ship's band for a tier: the one with the highest minimum at or below it, or none.</summary>
    public static WGEncounterShipTier? BandFor(WGEncounterShip ship, int? tier)
    {
        if (tier is not { } at)
            return null;

        WGEncounterShipTier? best = null;
        foreach (var band in ship.Tiers)
        {
            if (band.MinTier <= at && (best == null || band.MinTier > best.MinTier))
                best = band;
        }

        return best;
    }

    private bool TrySpawnShip(Entity<WGEncounterComponent> encounter, WGEncounterShip ship, string designation,
        WGEncounterManifestPrototype? manifest, EntityUid? spawner)
    {
        var band = BandFor(ship, encounter.Comp.Tier);
        var vessels = band?.Vessels ?? ship.Vessels;
        ProtoId<VesselPrototype>? vesselId = vessels.Count > 0 ? _random.Pick(vessels) : ship.Vessel;
        if (vesselId is not { } id || !_prototypes.TryIndex(id, out var vessel))
            return false;

        var state = new WGEncounterShipState
        {
            Group = Capped($"enc{encounter.Owner.Id}-{ship.Key}", WGCrewLimits.MaxGroup),
            Side = ship.Side.Length > 0 ? ship.Side : ship.Key,
            WarnRange = ship.WarnRange,
            AttackRange = ship.AttackRange,
            ZoneLines = ship.ZoneLines,
            ZoneTargets = ship.ZoneTargets,
            KnownThreatsOnly = ship.KnownThreatsOnly,
            SparesParked = ship.SparesParked,
            NpcTargetsOnly = ship.NpcTargetsOnly,
            PlayerTargetsOnly = ship.PlayerTargetsOnly,
            Icon = ship.Icon,
            Hunt = ship.Hunt || ship.Extort != null || ship.Abduct != null,
            Extort = ship.Extort is { } extort ? NewExtort(extort) : null,
            Abduct = ship.Abduct is { } abduct ? NewAbduct(abduct) : null,
            Disablers = ship.Disablers,
            Distress = ship.Distress,
            Evades = ship.Evades,
            Flees = ship.Flees,
            Stealth = ship.Stealth,
            Passengers = ship.Passengers.Count > 0,
            Vessel = id,
            Skill = band is { Skills.Count: > 0 } ? _random.Pick(band.Skills) : ship.Skill,
            Retrofit = band?.Retrofit ?? ship.Retrofit,
            Seed = _random.Next(),
            Name = Loc.GetString("wg-encounter-ship-name", ("vessel", vessel.Name), ("designation", designation)),
            Stranding = ship.Stranded == WGEncounterStranding.Random
                ? (_random.Prob(0.5f) ? WGEncounterStranding.Fuel : WGEncounterStranding.Thrusters)
                : ship.Stranded,
            Lurking = ship.Lurks && encounter.Comp.StartRadius > 0f,
        };
        encounter.Comp.Ships.Add(ship.Key, state);

        // Nobody near: the ship is a point on the map until somebody comes to look.
        var at = new MapCoordinates(encounter.Comp.Origin.Position + ship.Offset, encounter.Comp.Origin.MapId);
        if (encounter.Comp.Simulated)
        {
            SpawnProxy(encounter, ship, state, at);
            return true;
        }

        return Build(encounter, ship, state, at, manifest, spawner);
    }

    /// <summary>
    /// Strips the world loaders from a ship's consoles. A helm or gunnery console generates the world for 700 m around
    /// it, meant for a crew of players; a crew of NPCs would seed asteroid fields and drones wherever it wandered, for
    /// the cleanup to sweep away again. Players bring the world with them when they come to look.
    /// </summary>
    private void Unload(EntityUid grid)
    {
        var loaders = new List<EntityUid>();
        var query = EntityQueryEnumerator<WorldLoaderComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                loaders.Add(uid);
        }

        foreach (var uid in loaders)
        {
            RemComp<WorldLoaderComponent>(uid);
        }
    }

    private string PlaceName(EntityUid? place)
    {
        return place is { } uid && !TerminatingOrDeleted(uid) ? MetaData(uid).EntityName : Loc.GetString("wg-encounter-open-space");
    }

    private static string Capped(string text, int length)
    {
        return text.Length <= length ? text : text[..length];
    }

    /// <summary>The battlegroup a side's crews fly under: their own encounter's, or that of the one it is allied to.</summary>
    private static string Battlegroup(Entity<WGEncounterComponent> encounter, string side)
    {
        return side.Length > 0
            ? Capped($"enc{(encounter.Comp.AlliedTo ?? encounter.Owner).Id}-{side}", WGCrewLimits.MaxBattlegroup)
            : string.Empty;
    }

    /// <summary>Has an encounter's ships fight beside another's: a side of one name in both is one battlegroup, so one formation.</summary>
    public void Ally(Entity<WGEncounterComponent?> encounter, EntityUid with)
    {
        if (encounter.Owner == with || !Resolve(encounter, ref encounter.Comp, false) || !TryComp<WGEncounterComponent>(with, out var other))
            return;

        // Every alliance points at one encounter, so a chain of them stays one formation.
        var root = other.AlliedTo ?? with;
        if (root == encounter.Owner)
            return;

        encounter.Comp.AlliedTo = root;
        // Crews already aboard change battlegroup where they stand, paused or not; a ship's crew still to come takes it
        // as it is crewed. A side is the prototype's, as the crew's mission was planned: a ship written with none has no battlegroup.
        var sides = new Dictionary<string, string>();
        if (_prototypes.TryIndex(encounter.Comp.Prototype, out var prototype))
        {
            foreach (var ship in prototype.Ships)
            {
                if (encounter.Comp.Ships.TryGetValue(ship.Key, out var state))
                    sides[state.Group] = Battlegroup((encounter.Owner, encounter.Comp), ship.Side);
            }
        }

        var crews = AllEntityQuery<WGCrewComponent>();
        while (crews.MoveNext(out var crew))
        {
            if (sides.TryGetValue(crew.Group, out var battlegroup))
                crew.Battlegroup = battlegroup;
        }

        if (_building is { Mission: { } mission } building && building.Encounter.Owner == encounter.Owner)
            mission.Battlegroup = Battlegroup(building.Encounter, building.Ship.Side);

        // Encounters allied to this one follow it to its new ally.
        var followers = new List<EntityUid>();
        var allied = AllEntityQuery<WGEncounterComponent>();
        while (allied.MoveNext(out var uid, out var comp))
        {
            if (comp.AlliedTo == encounter.Owner)
                followers.Add(uid);
        }

        foreach (var follower in followers)
        {
            Ally(follower, root);
        }

        EntityManager.System<WGCrewEscortSystem>().Invalidate();
    }

    /// <summary>Marks an encounter as over. Its ships stay until players have left them, or jump out if it is transient.</summary>
    public void Resolve(Entity<WGEncounterComponent?> encounter, WGEncounterResolution resolution)
    {
        if (!Resolve(encounter, ref encounter.Comp, false) || encounter.Comp.Resolution != null)
            return;

        encounter.Comp.Resolution = resolution;
        encounter.Comp.ResolvedAt = _timing.CurTime;
        EndExtortCalls(encounter.Comp);
        foreach (var ship in encounter.Comp.Ships.Values)
        {
            EndAbduction(ship);
            _disablers.SetTarget(ship.Grid, null);
        }
        if (resolution is WGEncounterResolution.Completed or WGEncounterResolution.Expired
            && encounter.Comp.Lifetime == WGEncounterLifetime.Transient && !encounter.Comp.Pinned)
            encounter.Comp.JumpAt = _timing.CurTime + JumpDelay;
        Log.Info($"Encounter {encounter.Comp.Prototype} {ToPrettyString(encounter)} resolved: {resolution}.");
        var ev = new WGEncounterResolvedEvent(encounter, resolution);
        RaiseLocalEvent(encounter, ref ev, true);
    }

    /// <summary>Ends an encounter now and removes its ships and crews, wherever players are.</summary>
    public void End(Entity<WGEncounterComponent?> encounter)
    {
        if (!Resolve(encounter, ref encounter.Comp, false))
            return;

        Resolve(encounter, WGEncounterResolution.Ended);
        // Ending is final: a boarding party or stranded raiders posted on another ship go too.
        foreach (var ship in encounter.Comp.Ships.Values)
        {
            _setup.ClearGroup(ship.Group, keepCorpses: true);
        }

        Remove((encounter, encounter.Comp));
    }

    private void Remove(Entity<WGEncounterComponent> encounter)
    {
        foreach (var ship in encounter.Comp.Ships.Values)
        {
            RemoveShip(ship);
        }

        QueueDel(encounter);
    }

    private void RemoveShip(WGEncounterShipState ship)
    {
        ship.Removed = true;
        if (TerminatingOrDeleted(ship.Grid))
            return;

        // Whoever it still holds goes home rather than into space with the hull's last hand gone.
        // That includes one left in the chair by a crew that died first.
        if (ship.Abduct is { } holding && !ship.Virtual)
        {
            holding.Prisoner ??= holding.Cell is { } cell ? _cells.Buckled(cell) : null;
            AbductRelease(ship, holding, false);
        }

        if (ship.Virtual)
        {
            _objectives.Cancel(ship.Grid, ship.Group);
            Del(ship.Grid);
            return;
        }

        _setup.ClearCrew(ship.Grid, ship.Group, keepCorpses: true);
        // Anyone still aboard is left in space, not deleted with the hull.
        _lifecycle.UnparentPlayersFromGrid(ship.Grid, true, wgSpread: true);
    }

    /// <summary>Pushes an encounter's expiry and jump-out time forward by a span the event runner sat paused, so paused time does not count against it.</summary>
    public void Hold(Entity<WGEncounterComponent> encounter, TimeSpan span)
    {
        encounter.Comp.Expires += span;
        encounter.Comp.JumpAt += span;
    }

    /// <summary>While the event runner is paused, holds the timers of every encounter by the time since the last frame.</summary>
    private void HoldTimers()
    {
        if (!_scheduler.Paused)
        {
            _heldAt = TimeSpan.Zero;
            return;
        }

        var now = _timing.CurTime;
        var span = _heldAt == TimeSpan.Zero ? TimeSpan.Zero : now - _heldAt;
        _heldAt = now;
        if (span <= TimeSpan.Zero)
            return;

        var query = EntityQueryEnumerator<WGEncounterComponent>();
        while (query.MoveNext(out var uid, out var encounter))
        {
            Hold((uid, encounter), span);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        HoldTimers();
        StepSimulation();
        switch (_stage)
        {
            case PollStage.Waiting when _timing.CurTime >= _nextPoll:
                _nextPoll = _timing.CurTime + PollInterval;
                BeginPoll();
                break;
            case PollStage.Tending:
                TendSome();
                break;
            case PollStage.Planning:
                _stage = PollStage.Judging;
                PlanSimulation();
                break;
            case PollStage.Judging:
                _stage = PollStage.Waiting;
                JudgeAll();
                break;
        }
    }

    /// <summary>How far a poll has come. Each part has ticks of its own, so that no tick carries a whole poll.</summary>
    private enum PollStage : byte
    {
        Waiting,
        Tending,
        Planning,
        Judging,
    }

    /// <summary>Milliseconds a tick may spend tending encounters. At least one is always tended.</summary>
    private const double TendMs = 1;

    private readonly Queue<Entity<WGEncounterComponent>> _untended = new();
    private readonly System.Diagnostics.Stopwatch _pollWatch = new();
    private PollStage _stage;

    private void BeginPoll()
    {
        _running.Clear();
        _untended.Clear();
        var query = EntityQueryEnumerator<WGEncounterComponent>();
        while (query.MoveNext(out var uid, out var encounter))
        {
            _untended.Enqueue((uid, encounter));
        }

        _stage = PollStage.Tending;
    }

    /// <summary>Tends the next encounters of a poll until the tick's time is up.</summary>
    private void TendSome()
    {
        _pollWatch.Restart();
        // Read again each tick: one who has just boarded a hull must not have it swept from under them.
        FindPlayers();
        while (_untended.TryDequeue(out var encounter))
        {
            if (TerminatingOrDeleted(encounter))
                continue;

            TendOne(encounter, encounter.Comp);
            if (_pollWatch.Elapsed.TotalMilliseconds >= TendMs)
                return;
        }

        _stage = PollStage.Planning;
    }

    private void TendOne(EntityUid uid, WGEncounterComponent encounter)
    {
        if (encounter.Resolution == null)
        {
            if (!encounter.Begun && PlayerWithin(encounter, encounter.StartRadius) && HasPlayerTargets(encounter)
                && !Begin(encounter))
            {
                Remove((uid, encounter));
                return;
            }

            SkipBlockedOrders(encounter);
            Tend((uid, encounter));
            Retarget((uid, encounter));
            _running.Add((uid, encounter));
            return;
        }

        if (encounter.Resolution == WGEncounterResolution.Decided)
            FinishOrders(encounter);

        // An admin's ships are never swept up, whoever is near; he removes them with the encounter.
        if (!encounter.Pinned && !CleanUp(encounter))
            QueueDel(uid);
    }

    /// <summary>
    /// Judges every encounter once all have been tended, against the crews as the poll left them. Judging asks after a
    /// ship's living crew several times over, so the crew is indexed once for it, and again after anything resolves.
    /// </summary>
    private void JudgeAll()
    {
        if (_running.Count == 0)
            return;

        FindPlayers();
        // An attack may have been flown since its encounter was tended: it turns on the next enemy before it is judged.
        foreach (var (uid, encounter) in _running)
        {
            if (!TerminatingOrDeleted(uid))
                Retarget((uid, encounter));
        }

        var crews = _objectives.Snapshot();
        IndexCrew();
        foreach (var (uid, encounter) in _running)
        {
            if (encounter.Resolution != null || TerminatingOrDeleted(uid))
                continue;

            WGEncounterResolution? resolution;
            _crewIndexed = true;
            try
            {
                resolution = Judge(uid, encounter, crews);
            }
            finally
            {
                _crewIndexed = false;
            }

            if (resolution is not { } resolved)
                continue;

            Resolve((uid, encounter), resolved);
            IndexCrew();
        }

        _running.Clear();
    }

    /// <summary>The groups with anyone alive, where they are, and the groups with a living engineer, for a judging pass.</summary>
    private readonly HashSet<string> _livingGroups = new();
    private readonly HashSet<(string Group, EntityUid Grid)> _livingAboard = new();
    private readonly HashSet<string> _livingEngineers = new();

    /// <summary>Whether <see cref="HasLivingCrew"/> and <see cref="HasLivingEngineer"/> read the index; only while judging.</summary>
    private bool _crewIndexed;

    /// <summary>Walks the crew once, for the judging that follows.</summary>
    private void IndexCrew()
    {
        _livingGroups.Clear();
        _livingAboard.Clear();
        _livingEngineers.Clear();
        // Paused crew count: a ship in stasis still has its crew.
        var crew = AllEntityQuery<WGCrewComponent, TransformComponent>();
        while (crew.MoveNext(out var uid, out var member, out var xform))
        {
            if (!_mobs.IsAlive(uid))
                continue;

            _livingGroups.Add(member.Group);
            if (xform.GridUid is { } grid)
                _livingAboard.Add((member.Group, grid));
            if (HasComp<WGCrewEngineerComponent>(uid))
                _livingEngineers.Add(member.Group);
        }
    }

    /// <summary>How long a ship waits off a stop it could not dock at before it flies on.</summary>
    private const float DockFailedLoiter = 75f;

    /// <summary>
    /// A stop the ship could not dock at is not passed over at once: it loiters off it a while in place of the call,
    /// then flies on with the rest of its orders.
    /// </summary>
    private void LoiterInstead(WGEncounterShipState ship, NetEntity net)
    {
        Log.Info($"Encounter ship {ToPrettyString(ship.Grid)} could not dock; it loiters a while and moves on.");
        _objectives.Control(ship.Grid, ship.Group, WGCrewSetupAction.Skip);
        _objectives.TryGetQueue(ship.Grid, ship.Group, out var rest);
        var queue = new List<WGCrewObjective>(rest);
        if (queue.Count == 0 || queue[0].Kind != WGCrewObjectiveKind.Hold)
            queue.Insert(0, new WGCrewObjective { Kind = WGCrewObjectiveKind.Hold, Duration = DockFailedLoiter });
        // The wait it would have spent alongside is cut short; a stay with no end set is left as it is.
        else if (queue[0].Duration > DockFailedLoiter)
            queue[0] = new WGCrewObjective { Kind = WGCrewObjectiveKind.Hold, Duration = DockFailedLoiter };

        if (!_objectives.SetQueue(ship.Grid, ship.Group, queue) && rest.Count == 0)
            ship.Flown = true;
    }

    /// <summary>
    /// Nobody is there to unstick an encounter ship. A stop it cannot dock at is traded for a short wait off it; a
    /// target that is gone is passed over.
    /// </summary>
    private void SkipBlockedOrders(WGEncounterComponent encounter)
    {
        foreach (var ship in encounter.Ships.Values)
        {
            if (!ship.HasOrders || TerminatingOrDeleted(ship.Grid))
                continue;

            var status = _objectives.QueueStatus(ship.Grid, ship.Group);
            if (status is not ("dock-failed" or "target-lost"))
                continue;

            var net = GetNetEntity(ship.Grid);
            WGCrewObjectiveKind? head = _objectives.TryGetQueue(ship.Grid, ship.Group, out var headQueue) && headQueue.Count > 0
                ? headQueue[0].Kind
                : null;
            var stop = head is WGCrewObjectiveKind.Dock or WGCrewObjectiveKind.Loot or WGCrewObjectiveKind.Resupply
                or WGCrewObjectiveKind.Salvage;
            if (stop && status == "dock-failed")
            {
                LoiterInstead(ship, net);
                continue;
            }

            Log.Info($"Encounter ship {ToPrettyString(ship.Grid)} skips an order it cannot carry out.");
            _objectives.Control(ship.Grid, ship.Group, WGCrewSetupAction.Skip);
            // A stop that is gone is passed over whole: the wait there and the casting off go with it.
            for (var i = 0; stop && i < 2; i++)
            {
                if (!_objectives.TryGetQueue(ship.Grid, ship.Group, out var next) || next.Count == 0
                    || next[0].Kind is not (WGCrewObjectiveKind.Hold or WGCrewObjectiveKind.Undock))
                    break;

                _objectives.Control(ship.Grid, ship.Group, WGCrewSetupAction.Skip);
            }

            // Skipped to the end: a skip leaves the queue reading "pending", never "complete".
            if (!_objectives.TryGetQueue(ship.Grid, ship.Group, out var left) || left.Count == 0)
                ship.Flown = true;
        }
    }

    /// <summary>
    /// The ships left once a fight is decided still fly the orders they have, such as a freighter whose raiders are
    /// dead: a stop they cannot dock at is still passed over, and orders flown to the end still count as done.
    /// </summary>
    private void FinishOrders(WGEncounterComponent encounter)
    {
        SkipBlockedOrders(encounter);
        foreach (var ship in encounter.Ships.Values)
        {
            if (ship.HasOrders && !ship.Removed && !TerminatingOrDeleted(ship.Grid))
                Flown(ship);
        }
    }

    /// <summary>
    /// What a living crew does for its ship between orders: keeps the batteries charged, and once the ship has been
    /// without thrust for a while with no fight going on, calls for help, saying what it needs, and marks the
    /// encounter as a distress. A stranded ship is not topped up, and is rescued once it has kept its thrust a while.
    /// </summary>
    private void Tend(Entity<WGEncounterComponent> encounter)
    {
        var now = _timing.CurTime;
        foreach (var (key, ship) in encounter.Comp.Ships)
        {
            if (TerminatingOrDeleted(ship.Grid))
                continue;

            // A simulated ship has no crew to tend it; it only flies its orders. A simulated extorter still roams and
            // picks its mark off the map, and is spawned on its way to it, well before it is near enough to hail.
            if (ship.Building)
                continue;

            if (ship.Virtual)
            {
                if (ship.Extort is { Phase: WGExtortPhase.Roam or WGExtortPhase.Close } virtualExtort && encounter.Comp.Begun)
                    Extort(encounter, key, ship, virtualExtort);
                if (ship.Abduct is { Phase: WGAbductPhase.Roam or WGAbductPhase.Close } virtualAbduct && encounter.Comp.Begun)
                    Abduct(encounter, key, ship, virtualAbduct);
                continue;
            }

            // A ship that surrendered holds still and does nothing of its own until it is let go or fights again.
            if (ship.Surrendered)
                continue;

            if (ship.Flees > 0f && encounter.Comp.Begun)
                Flee(encounter, key, ship);
            if (ship.Abduct != null && encounter.Comp.Begun)
                Abduct(encounter, key, ship, ship.Abduct);
            else if (ship.Extort != null && encounter.Comp.Begun)
                Extort(encounter, key, ship, ship.Extort);
            else if (ship.Hunt && encounter.Comp.Begun)
                Hunt(ship);
            if (ship.Hunt && ship.Disablers.Count > 0)
                AimDisablers(ship, encounter.Comp.Begun);
            else if (encounter.Comp.Leash > 0f && ship.HasOrders)
                Recall(encounter.Comp, ship);

            if (HoldsForVisitors(ship) && ship.HasOrders)
                Serve(ship);

            // A persistent ship outlives its first stores: its engineer's crate is topped up, and with no engineer left,
            // or a plant he let burn dry, the plant is kept running as a fighter's is.
            // In stasis the crate and plant are paused and not found, so a restock that falls due waits for it to wake.
            var persistent = encounter.Comp.Lifetime == WGEncounterLifetime.Persistent;
            var awake = !_stasis.IsAsleep(ship.Grid);
            if (awake && (ship.AutoRefuel || persistent && (!HasLivingEngineer(ship) || _work.PlantDry(ship.Grid)))
                && !IsStranded(ship) && HasLivingCrew(ship))
                _work.Refuel(ship.Grid);
            else if (awake && persistent && now >= ship.NextStock && !IsStranded(ship) && HasLivingCrew(ship))
            {
                ship.NextStock = now + StockInterval;
                _work.RestockFuel(ship.Grid);
            }

            var adrift = _status.IsAdrift(ship.Grid);
            if (IsStranded(ship))
            {
                // Under way means able to drive ahead: a side thruster alone nudges a wrecked ship, it doesn't rescue it.
                var driving = !adrift && (ship.Stranding != WGEncounterStranding.Thrusters || HasForwardThrust(ship.Grid));
                ship.UnderwaySince = driving ? ship.UnderwaySince ?? now : null;
                if (ship.UnderwaySince is { } underway && now - underway >= RescueDelay)
                    Rescue(encounter, key, ship);
            }

            var fighting = _alerts.IsAlerted(ship.Grid, ship.Group);
            if (!adrift || fighting)
            {
                ship.AdriftSince = null;
                continue;
            }

            ship.AdriftSince ??= now;
            if (!ship.Distress || now - ship.AdriftSince < AdriftDelay || now < ship.NextDistress)
                continue;

            var position = _transform.GetMapCoordinates(ship.Grid).Position;
            if (!TrySay(ship, AnnounceChannel, Loc.GetString("wg-encounter-distress-adrift",
                    ("name", MetaData(ship.Grid).EntityName), ("x", (int) position.X), ("y", (int) position.Y),
                    ("need", Need(ship)))))
                continue;

            ship.NextDistress = now + DistressRepeat;
            encounter.Comp.Category = WGEncounterCategory.Distress;
            encounter.Comp.Hidden = false;
        }
    }

    /// <summary>
    /// A ship with passengers stays put while players are aboard or docked with it, or while it holds for a ship that
    /// hailed it: its next leg would cast off with them. Its orders carry on once they have gone.
    /// </summary>
    private void Serve(WGEncounterShipState ship)
    {
        var customers = PlayersAboard(ship.Grid) || ship.HeldUntil is { } until && _timing.CurTime < until;
        if (customers == ship.Serving)
            return;

        // A queue already flown has no leg left to hold back, and pausing it would hide that it is done.
        if (customers && _objectives.QueueStatus(ship.Grid, ship.Group) == "complete")
            return;

        ship.Serving = customers;
        _objectives.Control(ship.Grid, ship.Group, customers ? WGCrewSetupAction.Pause : WGCrewSetupAction.Resume);
    }

    /// <summary>Whether any of a ship's engineers is alive, wherever he is.</summary>
    public bool HasLivingEngineer(WGEncounterShipState ship)
    {
        if (_crewIndexed)
            return _livingEngineers.Contains(ship.Group);

        var engineers = AllEntityQuery<WGCrewEngineerComponent, WGCrewComponent>();
        while (engineers.MoveNext(out var uid, out _, out var member))
        {
            if (member.Group == ship.Group && _mobs.IsAlive(uid))
                return true;
        }

        return false;
    }

    /// <summary>Whether any of a ship's crew is alive: aboard it, or with <paramref name="anywhere"/> wherever they are.</summary>
    public bool HasLivingCrew(WGEncounterShipState ship, bool anywhere = false)
    {
        if (ship.Virtual || ship.Building)
            return !TerminatingOrDeleted(ship.Grid);

        if (_crewIndexed)
            return anywhere ? _livingGroups.Contains(ship.Group) : _livingAboard.Contains((ship.Group, ship.Grid));

        var crew = AllEntityQuery<WGCrewComponent, TransformComponent>();
        while (crew.MoveNext(out var uid, out var member, out var xform))
        {
            if (member.Group == ship.Group && (anywhere || xform.GridUid == ship.Grid) && _mobs.IsAlive(uid))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a ship is still in the fight: its hull is there and not disabled or wrecked, any of its crew live,
    /// aboard or not, and its helm has not gone unmanned for two minutes. A stranded ship waiting for rescue is not
    /// out of it for being unable to move or shoot. A side is in the fight while any of its ships is.
    /// </summary>
    public bool InFight(WGEncounterShipState ship)
    {
        // A simulated ship is in it until it is beaten in a simulated fight or spawned and beaten for real; one half
        // built is in it until it is finished.
        if (ship.Virtual || ship.Building)
            return !TerminatingOrDeleted(ship.Grid);

        // A hulk has no crew to lose: it is there until somebody claims it or its time runs out.
        if (ship.Derelict)
            return !TerminatingOrDeleted(ship.Grid);

        // A ship that surrendered is beaten, its crew alive or not.
        return !ship.Surrendered && !TerminatingOrDeleted(ship.Grid) && (IsStranded(ship) || !_status.IsDisabled(ship.Grid))
            && HasLivingCrew(ship, anywhere: true)
            && (ship.NoPilotSince is not { } since || _timing.CurTime - since < NoPilotGrace);
    }

    /// <summary>Whether a ship is out of the fight only because nobody has manned its helm for two minutes: hull sound and crew alive.</summary>
    public bool OutForWantOfPilot(WGEncounterShipState ship)
    {
        return !ship.Derelict && !TerminatingOrDeleted(ship.Grid) && (IsStranded(ship) || !_status.IsDisabled(ship.Grid))
            && HasLivingCrew(ship, anywhere: true) && !InFight(ship);
    }

    /// <summary>Whether a ship is out of the fight only because its guns or thrust lost power: hull whole, crew alive.</summary>
    public bool OutForWantOfPower(WGEncounterShipState ship)
    {
        return !ship.Derelict && !TerminatingOrDeleted(ship.Grid) && !IsStranded(ship) && _status.IsStarved(ship.Grid)
            && HasLivingCrew(ship, anywhere: true) && !InFight(ship);
    }

    /// <summary>How long a ship with orders may have nobody at its helm before it is out of the encounter.</summary>
    private static readonly TimeSpan NoPilotGrace = TimeSpan.FromMinutes(2);

    /// <summary>Whether a queue's status says its ship has no pilot to fly it: none alive, none aboard or none at the helm.</summary>
    private static bool Unpiloted(string? status)
    {
        return status is "no-pilot" or "pilot-away" or "awaiting-helm";
    }

    /// <summary>A task that never finishes by itself: a hold, loiter, circle, follow or escort with no duration.</summary>
    private static bool Endless(WGCrewObjective objective)
    {
        return objective.Kind is (WGCrewObjectiveKind.Hold or WGCrewObjectiveKind.Loiter or WGCrewObjectiveKind.Circle
            or WGCrewObjectiveKind.Follow or WGCrewObjectiveKind.Escort) && objective.Duration <= 0f;
    }

    /// <summary>
    /// Whether a ship has flown the queue it was last given. Only its crew's own report counts, and it is kept once
    /// seen: a queue paused or resumed after it ran out means nothing.
    /// </summary>
    private bool Flown(WGEncounterShipState ship)
    {
        if (ship.Flown)
            return true;

        // A queue that is gone, cleared by an admin, has nothing left to fly either.
        var status = _objectives.QueueStatus(ship.Grid, ship.Group);
        ship.Flown = status == null
            || status == "complete" && (!_objectives.TryGetQueue(ship.Grid, ship.Group, out var left) || left.Count == 0);
        return ship.Flown;
    }

    /// <summary>
    /// How the encounter has ended, if it has. Its orders are done once every ship with orders that can finish has
    /// flown them or is gone; a ship left on an endless task, such as an escort, doesn't hold the rest up. Its time
    /// does not run out while players are on its open warrant.
    /// </summary>
    private WGEncounterResolution? Judge(EntityUid uid, WGEncounterComponent encounter, List<WGCrewSetupCrew> crews)
    {
        // Not judged while one of its ships is half built.
        if (encounter.Ships.Values.Any(ship => ship.Building))
            return null;

        var sides = new HashSet<string>();
        var fighting = new HashSet<string>();
        var ordered = 0;
        var done = 0;
        foreach (var ship in encounter.Ships.Values)
        {
            sides.Add(ship.Side);
            // The crew hand the helm on when a pilot falls; a ship none can fly, or whose helm none reaches, ages out.
            // One in stasis doesn't: nobody aboard can move, so the pilot may have been on the way to it.
            if (ship.HasOrders && !TerminatingOrDeleted(ship.Grid) && !_stasis.IsAsleep(ship.Grid)
                && Unpiloted(_objectives.QueueStatus(ship.Grid, ship.Group)))
                ship.NoPilotSince ??= _timing.CurTime;
            else
                ship.NoPilotSince = null;

            if (InFight(ship))
                fighting.Add(ship.Side);
            if (!ship.HasOrders)
                continue;

            if (TerminatingOrDeleted(ship.Grid))
            {
                ordered++;
                done++;
                continue;
            }

            var net = GetNetEntity(ship.Grid);
            var row = crews.FirstOrDefault(crew => crew.Grid == net && crew.Group == ship.Group);
            if (row != null && row.Objectives.Count > 0 && Endless(row.Objectives[0]))
                continue;

            ordered++;
            if (Flown(ship))
                done++;
        }

        if (fighting.Count == 0)
        {
            // A persistent ship that only lost power, with nobody shooting at it, is not beaten: its engineer and the restock bring it back.
            if (encounter.Lifetime == WGEncounterLifetime.Persistent && encounter.ShipHits.Count == 0 && encounter.Kills.Count == 0 && encounter.Ships.Values.Any(OutForWantOfPower))
                return null;
            // A helm left unmanned, with no player having hit the ship, is a stall and not a kill; the campaign ends it the same way.
            if (encounter.ShipHits.Count == 0 && encounter.Kills.Count == 0 && encounter.Ships.Values.Any(OutForWantOfPilot))
                return WGEncounterResolution.Ended;
            return WGEncounterResolution.Destroyed;
        }
        if (sides.Count > 1 && fighting.Count == 1)
            return WGEncounterResolution.Decided;
        // Neither the clock nor finished orders take ships away from a fight players are in.
        if (encounter.Ships.Values.Any(FoughtLately))
            return null;
        // A persistent encounter stays for the round, an admin's until he ends it: finished orders and the clock don't
        // end either.
        if (encounter.Lifetime == WGEncounterLifetime.Persistent || encounter.Pinned)
            return null;
        if (ordered > 0 && done == ordered)
            return WGEncounterResolution.Completed;
        if (encounter.Expires is { } expires && _timing.CurTime >= expires && !WarrantContested(uid, encounter))
            return WGEncounterResolution.Expired;
        return null;
    }

    /// <summary>
    /// Whether players are on an encounter's open warrant: one of its ships is alerted, or has a living player aboard,
    /// docked with it or within the warrant's paying range.
    /// </summary>
    private bool WarrantContested(EntityUid uid, WGEncounterComponent encounter)
    {
        if (_bounties.Pool(uid) == null)
            return false;

        foreach (var ship in encounter.Ships.Values)
        {
            if (TerminatingOrDeleted(ship.Grid))
                continue;

            if (_alerts.IsAlerted(ship.Grid, ship.Group) || PlayersAboard(ship.Grid))
                return true;

            var here = _transform.GetMapCoordinates(ship.Grid);
            foreach (var player in _players)
            {
                if (player.MapId == here.MapId
                    && (player.Position - here.Position).LengthSquared() <= WGEncounterBountySystem.PayRange * WGEncounterBountySystem.PayRange)
                    return true;
            }
        }

        return false;
    }

    private void FindPlayers()
    {
        _players.Clear();
        _playerGrids.Clear();
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            // A body without a mob state still counts; ghosts and the dead don't.
            if (HasComp<Content.Shared.Ghost.GhostComponent>(uid) || _mobs.IsDead(uid))
                continue;

            _players.Add(_transform.GetMapCoordinates(uid, xform));
            if (xform.GridUid is { } grid)
                _playerGrids.Add(grid);
        }
    }

    /// <summary>Whether a living player is aboard a ship or on a grid docked with it, as of the last poll.</summary>
    private bool PlayersAboard(EntityUid grid)
    {
        if (_playerGrids.Contains(grid))
            return true;

        foreach (var dock in _docking.GetDocks(grid))
        {
            // A station it is docked at always has people on it; only a player's ship alongside holds it back.
            if (dock.Comp.DockedWith is { } other && Transform(other).GridUid is { } docked && _playerGrids.Contains(docked)
                && (!HasComp<Content.Shared.Station.Components.StationMemberComponent>(docked)
                    || HasComp<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(docked)))
                return true;
        }

        return false;
    }

    /// <summary>Whether a ship is docked with a player-owned ship, crewed or not.</summary>
    private bool DockedWithPlayerShip(EntityUid grid)
    {
        foreach (var dock in _docking.GetDocks(grid))
        {
            if (dock.Comp.DockedWith is { } other && Transform(other).GridUid is { } docked
                && HasComp<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(docked))
                return true;
        }

        return false;
    }

    /// <summary>Whether a ship fought players within the combat grace.</summary>
    public bool FoughtLately(WGEncounterShipState ship)
    {
        return ship.LastFought is { } fought && _timing.CurTime - fought < _combatGrace;
    }

    /// <summary>
    /// Whether a resolved encounter's ships have lingered long enough, counted from the last time players visited or
    /// fought any of them: whoever is working through the wrecks one by one keeps the rest.
    /// </summary>
    private bool Overdue(WGEncounterComponent encounter)
    {
        if (encounter.ResolvedAt is not { } last)
            return false;

        foreach (var ship in encounter.Ships.Values)
        {
            if (ship.LastVisited is { } visited && visited > last)
                last = visited;
            if (ship.LastFought is { } fought && fought > last)
                last = fought;
        }

        return _timing.CurTime - last >= _cleanupLinger;
    }

    /// <summary>
    /// Removes the ships of a resolved encounter that players have left alone, or that have lingered long enough
    /// with nobody aboard or docked, however near players are. False once none is left.
    /// </summary>
    private bool CleanUp(WGEncounterComponent encounter)
    {
        var now = _timing.CurTime;
        var overdue = Overdue(encounter);
        var remaining = false;
        foreach (var ship in encounter.Ships.Values)
        {
            if (TerminatingOrDeleted(ship.Grid))
            {
                // Raiders left aboard their prey fight on for a while after their ship is gone, then go too.
                if (ship.Hunt && HasLivingCrew(ship, anywhere: true))
                {
                    if (overdue)
                        _setup.ClearGroup(ship.Group, keepCorpses: true);
                    else
                        remaining = true;
                }

                continue;
            }

            // A hull a drydock is breaking stays until its cranes have left it alone a while.
            if (TryComp<WGHulkComponent>(ship.Grid, out var hulk) && now - hulk.LastWork < HulkLinger)
            {
                remaining = true;
                continue;
            }

            // A ship docked with a player's ship, or left by its last visitor only a short while ago, stays: no hull
            // vanishes the moment a player steps off it to fetch tools or loot.
            var visited = PlayersAboard(ship.Grid) || DockedWithPlayerShip(ship.Grid);
            if (visited)
                ship.LastVisited = now;
            else if (ship.LastVisited is { } visit && now - visit < _cleanupGrace)
                visited = true;

            // A ship players have just fought stays, jump or linger: they may still be at it, or about to strip the wreck.
            if (FoughtLately(ship))
            {
                ship.Quiet = null;
                remaining = true;
                continue;
            }

            if (encounter.JumpAt is { } jump)
            {
                // A ship jumps out only once nobody is aboard or docked with it: a trader waits for its customers, and
                // no hull vanishes from under a player who is working on it, or as he pulls up to a wreck.
                if (now >= jump && !visited && (overdue || !AwaitsSalvage(ship)))
                    RemoveShip(ship);
                else
                    remaining = true;
                continue;
            }

            if (visited)
            {
                ship.Quiet = null;
                remaining = true;
                continue;
            }

            if (overdue)
            {
                RemoveShip(ship);
                continue;
            }

            var here = _transform.GetMapCoordinates(ship.Grid);
            var near = false;
            foreach (var player in _players)
            {
                if (player.MapId == here.MapId && (player.Position - here.Position).LengthSquared() <= _cleanupRange * _cleanupRange)
                {
                    near = true;
                    break;
                }
            }

            if (near || AwaitsSalvage(ship))
                ship.Quiet = null;
            else
                ship.Quiet ??= _timing.CurTime;

            if (ship.Quiet is { } quiet && _timing.CurTime - quiet >= _cleanupDelay)
                RemoveShip(ship);
            else
                remaining = true;
        }

        return remaining;
    }
}
