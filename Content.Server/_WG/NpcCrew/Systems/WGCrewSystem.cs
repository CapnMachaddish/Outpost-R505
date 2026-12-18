using Robust.Shared.Map.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcIntents;
using Content.Server._WG.Numob;
using Content.Server.Humanoid.Systems;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Components;
using Content.Shared.Damage;
using Content.Shared.Access.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Medical.SuitSensor;
using Content.Shared.Roles;
using Content.Server.NPC.Systems;
using Content.Server.Medical.SuitSensors;
using Content.Server.KillTracking;
using Content.Server.Radiation.Components;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.SSDIndicator;
using Content.Shared.Zombies;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Spawns crew, keeps the HTN blackboard in step with <see cref="WGCrewComponent"/>, puts role titles on names and
/// reports crew going down.
/// </summary>
public sealed partial class WGCrewSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private WGCrewAccessSystem _crewAccess = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SuitSensorSystem _suitSensors = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private WGNpcIntentSystem _intents = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private MobSensesSystem _senses = default!;

    private readonly List<EntityUid> _expired = new();
    private TimeSpan _nextKeep;

    /// <summary>How long a crewman with no attack memory length of its own holds a grudge.</summary>
    public static readonly TimeSpan DefaultGrudge = TimeSpan.FromSeconds(60);

    /// <summary>How long a blow is kept in <see cref="WGCrewComponent.Struck"/>.</summary>
    private static readonly TimeSpan StruckKept = TimeSpan.FromSeconds(30);

    /// <summary>Blackboard key holding the duty name; selects the duty branch of the crew HTN root.</summary>
    public const string DutyKey = "WGCrewDuty";

    /// <summary>Blackboard key holding the post coordinates.</summary>
    public const string PostKey = "WGCrewPost";

    /// <summary>Blackboard key holding how close to the post counts as being there.</summary>
    public const string PostRangeKey = "WGCrewPostRange";

    /// <summary>Blackboard key holding how far from the post a crewman strays before it walks back to it.</summary>
    public const string PostLeaveRangeKey = "WGCrewPostLeaveRange";

    /// <summary>
    /// Sends a crewman to a patrol point for one leg of its round. It only moves where it walks to (the
    /// <see cref="PostKey"/> blackboard point); its standing post (<see cref="WGCrewComponent.Post"/>) stays, and
    /// changes only through <see cref="SetPost(Entity{WGCrewComponent?}, EntityCoordinates?)"/>.
    /// </summary>
    public void SetPatrolPoint(EntityUid uid, WGCrewComponent crew, HTNComponent htn, EntityCoordinates point)
    {
        WritePostPoint(uid, crew, htn, point);
    }

    /// <summary>
    /// Writes the point a crewman walks to. Until it reaches the point it walks there from anywhere past
    /// <see cref="WGCrewComponent.PostRange"/>; <see cref="MarkPostReached"/> then widens that to the leave range.
    /// </summary>
    private void WritePostPoint(EntityUid uid, WGCrewComponent crew, HTNComponent htn, EntityCoordinates point)
    {
        crew.PostReached = false;
        _npc.SetBlackboard(uid, PostLeaveRangeKey, crew.PostRange, htn);
        _npc.SetBlackboard(uid, PostKey, point, htn);
    }

    /// <summary>Marks the crewman's post reached once it stands within its range, so small nudges no longer send it back.</summary>
    public void MarkPostReached(EntityUid uid, WGCrewComponent crew, HTNComponent htn, TransformComponent xform)
    {
        if (crew.PostReached || !htn.Blackboard.TryGetValue<EntityCoordinates>(PostKey, out var post, EntityManager)
            || !_transform.InRange(post, xform.Coordinates, crew.PostRange))
            return;

        crew.PostReached = true;
        _npc.SetBlackboard(uid, PostLeaveRangeKey, Math.Max(crew.PostLeaveRange, crew.PostRange), htn);
    }

    public override void Initialize()
    {
        base.Initialize();

        // After the random name so the title goes in front of the final name. Every map-init subscription a system
        // makes must share one ordering, so the spawn point carries the same constraint.
        SubscribeLocalEvent<WGCrewComponent, MapInitEvent>(OnCrewMapInit, after: [typeof(RandomHumanoidAppearanceSystem)]);
        SubscribeLocalEvent<WGCrewSpawnPointComponent, MapInitEvent>(OnSpawnPointMapInit, after: [typeof(RandomHumanoidAppearanceSystem)]);
        SubscribeLocalEvent<WGCrewComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<WGCrewComponent, WGStripAttemptEvent>(OnGettingStripped);
        // Before numob picks the zombie's family, which a crewman would otherwise keep.
        SubscribeLocalEvent<WGCrewComponent, EntityZombifiedEvent>(OnZombified, before: [typeof(NumobSystem)]);
        SubscribeLocalEvent<NPCRetaliationComponent, BeforeDamageChangedEvent>(OnBeforeCrewDamage,
            before: [typeof(Content.Shared._Onyx.Wounds.WoundDamageRoutingSystem)]);
        SubscribeLocalEvent<WGCrewComponent, MobCommandEndedEvent>(OnCommandEnded);
        InitializePanic();
    }

    /// <summary>The grid a crewman serves: its post's grid, or the grid it stands on without a post.</summary>
    public EntityUid? HomeGrid(EntityUid uid, WGCrewComponent? crew = null)
    {
        if (!Resolve(uid, ref crew, false))
            return null;
        return crew.Post?.EntityId ?? Transform(uid).GridUid;
    }

    /// <summary>The ship the crewman spawned on (<see cref="WGCrewComponent.HomeShip"/>), null once it is gone.</summary>
    public EntityUid? HomeShip(EntityUid uid, WGCrewComponent? crew = null)
    {
        if (!Resolve(uid, ref crew, false) || crew.HomeShip is not { } ship || TerminatingOrDeleted(ship))
            return null;
        return ship;
    }

    /// <summary>
    /// Whether a crewman may work a console on this grid: one with no post serves where it stands, one posted to a
    /// grid serves only that grid, and one whose posted grid is gone serves none.
    /// </summary>
    public bool MayCrewGrid(EntityUid uid, EntityUid grid)
    {
        if (!TryComp<WGCrewComponent>(uid, out var crew) || crew.Post is not { } post || post.EntityId == grid)
            return true;

        return !TerminatingOrDeleted(post.EntityId) && !HasComp<Robust.Shared.Map.Components.MapGridComponent>(post.EntityId);
    }

    /// <summary>Whether the crewman's ship lets this attacker off (<see cref="WGCrewForgiveEvent"/>).</summary>
    public bool Forgives(EntityUid crew, EntityUid attacker)
    {
        if (crew == attacker || HomeGrid(crew) is not { } home)
            return false;

        var ev = new WGCrewForgiveEvent(crew, attacker);
        RaiseLocalEvent(home, ref ev);
        return ev.Forgiven;
    }

    /// <summary>Whether the crewman's AI is running: an asleep NPC acts on nothing it is handed.</summary>
    public bool IsAwake(EntityUid uid)
    {
        return TryComp<HTNComponent>(uid, out var htn) && htn.Enabled && _npc.IsAwake(uid, htn);
    }

    /// <summary>One crew is the same group label serving the same home grid.</summary>
    public bool SameCrew(EntityUid first, EntityUid second)
    {
        return TryComp<WGCrewComponent>(first, out var a) && TryComp<WGCrewComponent>(second, out var b)
            && a.Group == b.Group && HomeGrid(first, a) is { } home && HomeGrid(second, b) == home;
    }

    /// <summary>
    /// The mob behind a damage origin (<see cref="NumobSystem.Attacker"/>), safe for an origin already gone. Kept for
    /// modules outside NpcCrew; crew code calls numob's directly.
    /// </summary>
    public EntityUid Wielder(EntityUid origin)
    {
        return TerminatingOrDeleted(origin) ? origin : _numob.Attacker(origin);
    }

    /// <summary>Records an attack on a crewman before the event is cancelled by wound routing.</summary>
    private void OnBeforeCrewDamage(Entity<NPCRetaliationComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !TryComp<WGCrewComponent>(ent.Owner, out var crew)
            || !args.Damage.AnyPositive()
            || !_numob.TryAttacker(ent.Owner, args.Origin, out var attacker))
        {
            return;
        }

        // A mounted gun or a blast is not somebody to go after; the ship it came from is answered as a ship.
        if (!Remember(ent.Owner, attacker, struck: true))
            return;

        // Shot at, it answers on this tick's plan, not when the cached look round falls due.
        _senses.Rethink(ent.Owner);
        if (HomeGrid(ent.Owner, crew) is { } home)
            AnswerAttack(home, crew.Group, attacker);
    }

    /// <summary>
    /// Going through a living crewman's pockets is an attack on it and its crew. A thief nobody notices gets away
    /// with it, and the dead and the downed can't object.
    /// </summary>
    private void OnGettingStripped(Entity<WGCrewComponent> ent, ref WGStripAttemptEvent args)
    {
        var thief = args.User;
        if (args.Stealth || !_mobs.IsAlive(ent) || HasComp<ActorComponent>(ent)
            || !Remember(ent, thief, struck: true))
            return;

        if (HomeGrid(ent, ent.Comp) is { } home)
            AnswerAttack(home, ent.Comp.Group, thief);
    }

    /// <summary>
    /// The one way a crewman takes a grudge against someone who attacked or robbed it or its crew: numob's timed
    /// grudge (<see cref="Grudge"/>), whatever the attacker's faction. A blow on it itself (<paramref name="struck"/>)
    /// is also noted in <see cref="WGCrewComponent.Struck"/>. False, and nothing remembered, for no mob, itself, its own
    /// crew or someone its ship forgives.
    /// </summary>
    public bool Remember(EntityUid uid, EntityUid attacker, bool struck = false)
    {
        if (attacker == uid || TerminatingOrDeleted(attacker) || !HasComp<MobStateComponent>(attacker)
            || SameCrew(uid, attacker) || Forgives(uid, attacker))
            return false;

        Grudge(uid, attacker);
        if (struck && TryComp<WGCrewComponent>(uid, out var crew))
            crew.Struck[attacker] = _timing.CurTime;
        return true;
    }

    /// <summary>
    /// Makes a crewman hostile to an attacker of it or its crew for its attack memory's length
    /// (<see cref="NPCRetaliationComponent.AttackMemoryLength"/>, else <see cref="DefaultGrudge"/>), as numob's grudge.
    /// </summary>
    public void Grudge(EntityUid uid, EntityUid attacker)
    {
        var length = CompOrNull<NPCRetaliationComponent>(uid)?.AttackMemoryLength ?? DefaultGrudge;
        _aggro.Grudge(uid, attacker, _timing.CurTime + length);
    }

    /// <summary>Whether the crewman holds a grudge on the target: it attacked it or its crew lately.</summary>
    public bool HasGrudge(EntityUid uid, EntityUid target) => _aggro.HasGrudge(uid, target);

    /// <summary>
    /// Whether the target struck this crewman itself lately, by numob's memory: its last attacker within its threat
    /// memory, or a known hostile whose damage to it has not yet faded. A crewmate's attack does not count.
    /// </summary>
    public bool StruckBy(EntityUid uid, EntityUid target)
    {
        if (_senses.Sense(uid) is not { } senses)
            return false;

        return senses.Threat == target && _timing.CurTime < senses.ThreatUntil
               || _senses.GetKnown(uid, target) is { Damage: > 0f };
    }

    /// <summary>The crewman's rule of engagement, numob's <see cref="MobRulesComponent.Engagement"/>.</summary>
    public MobEngagement GetEngagement(EntityUid uid)
    {
        return CompOrNull<MobRulesComponent>(uid)?.Engagement ?? MobEngagement.OnSight;
    }

    /// <summary>
    /// Whether a crewman takes on whoever attacks its crew or will not leave its ship: everyone but the cowards, who
    /// panic instead, and the hands at the shuttle console and the guns, which stay manned.
    /// </summary>
    public bool IsFighter(EntityUid uid, WGCrewComponent crew)
    {
        return GetEngagement(uid) != MobEngagement.Never
               && crew.Duty != WGCrewDuties.Pilot && crew.Duty != WGCrewDuties.Gunnery;
    }

    /// <summary>
    /// The crew's one ship-wide alarm, for an attack on a crewman, a theft, a stranger who would not leave, a crewman
    /// downed or the ship tampered with. Every crewman aboard who fights is told of the culprit through numob
    /// (<see cref="MobSensesSystem.Report"/>) and holds a grudge on it, the shuttle console and the guns too when
    /// <paramref name="stations"/>; those who never fight panic. The culprit is revealed and its ship is wanted.
    /// </summary>
    public void AnswerAttack(EntityUid grid, string group, EntityUid attacker, bool stations = false)
    {
        if (TerminatingOrDeleted(attacker) || !HasComp<MobStateComponent>(attacker) || !_mobs.IsAlive(attacker))
            return;

        // A delayed crew death must not revoke mercy while the attacker is still down.
        var renewFight = stations && !_numob.IsDowned(attacker);
        // Every crewman below shares the group and home grid, so being of its crew is the attacker's alone.
        var ownCrew = TryComp<WGCrewComponent>(attacker, out var attackerCrew) && attackerCrew.Group == group
            && HomeGrid(attacker, attackerCrew) == grid;
        var query = EntityQueryEnumerator<WGCrewComponent, HTNComponent>();
        while (query.MoveNext(out var uid, out var member, out _))
        {
            if (uid == attacker || member.Group != group || HomeGrid(uid, member) != grid
                || !_mobs.IsAlive(uid) || HasComp<ActorComponent>(uid) || ownCrew)
                continue;

            if (GetEngagement(uid) == MobEngagement.Never)
            {
                Panic(uid, attacker);
                continue;
            }

            if (!stations && !IsFighter(uid, member))
                continue;

            if (renewFight)
                _intents.Provoked(uid, attacker);

            _senses.Report(uid, attacker, alert: true);
            Grudge(uid, attacker);
            _senses.Rethink(uid);
        }

        EntityManager.System<WGCrewStealthSystem>().Reveal(attacker);
        if (!_wanted.TryGetValue((grid, group), out var wanted))
            _wanted[(grid, group)] = wanted = new Dictionary<EntityUid, TimeSpan>();
        wanted[attacker] = _timing.CurTime + WantedTime;
        ReportShip(grid, group, attacker);
        var answered = new WGCrewAttackAnsweredEvent(group, attacker);
        RaiseLocalEvent(grid, ref answered);
    }

    /// <summary>How long after its last attack on a crew an attacker's ship is taken for an enemy vessel.</summary>
    public static readonly TimeSpan WantedTime = TimeSpan.FromMinutes(3);

    private readonly Dictionary<(EntityUid Grid, string Group), Dictionary<EntityUid, TimeSpan>> _wanted = new();
    private readonly List<(EntityUid Grid, string Group)> _settled = new();

    /// <summary>
    /// The ship a crew's attacker is aboard has attacked the crew's ship as surely as if it had fired on it. For an
    /// attacker with a crew of its own that is its own ship, wherever it stands.
    /// </summary>
    private void ReportShip(EntityUid grid, string group, EntityUid attacker)
    {
        var ship = TryComp<WGCrewComponent>(attacker, out var crew) && !HasComp<ActorComponent>(attacker)
            ? HomeGrid(attacker, crew)
            : Transform(attacker).GridUid;
        if (ship is { } vessel && vessel != grid)
            EntityManager.System<WGCrewAlertSystem>().ReportShipThreat(grid, group, vessel);
    }

    /// <summary>Keeps the ships of a crew's recent attackers reported, and forgets attackers whose time is up.</summary>
    private void UpdateWanted(TimeSpan now)
    {
        _settled.Clear();
        foreach (var (key, wanted) in _wanted)
        {
            _expired.Clear();
            foreach (var (attacker, until) in wanted)
            {
                if (now >= until || TerminatingOrDeleted(attacker) || !_mobs.IsAlive(attacker) || TerminatingOrDeleted(key.Grid))
                    _expired.Add(attacker);
                else
                    ReportShip(key.Grid, key.Group, attacker);
            }
            foreach (var attacker in _expired)
                wanted.Remove(attacker);
            if (wanted.Count == 0)
                _settled.Add(key);
        }
        foreach (var key in _settled)
            _wanted.Remove(key);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        // Once a second, wanted ships are reported again and the strike ledger is pruned. Grudges lapse in MobAggro.
        if (now < _nextKeep)
            return;

        _nextKeep = now + TimeSpan.FromSeconds(1);
        UpdateWanted(now);
        var query = EntityQueryEnumerator<WGCrewComponent>();
        while (query.MoveNext(out _, out var crew))
        {
            if (crew.Struck.Count == 0)
                continue;

            _expired.Clear();
            foreach (var (attacker, at) in crew.Struck)
            {
                if (now >= at + StruckKept || TerminatingOrDeleted(attacker))
                    _expired.Add(attacker);
            }
            foreach (var attacker in _expired)
                crew.Struck.Remove(attacker);
        }
    }

    private void OnCrewMapInit(EntityUid uid, WGCrewComponent component, MapInitEvent args)
    {
        if (component.HomeShip == null && Transform(uid).GridUid is { } spawnShip)
        {
            component.HomeShip = spawnShip;
            component.HomeSpot = Transform(uid).Coordinates;
        }
        Apply((uid, component));
    }

    private void OnMobStateChanged(EntityUid uid, WGCrewComponent component, MobStateChangedEvent args)
    {
        EntityManager.System<WGCrewEscortSystem>().Invalidate();
        _crewAccess.SetDown(uid, component, args.NewMobState);
        if (args.NewMobState == MobState.Alive)
            return;

        // Its SRD stays on it as an item, for a crewmate to take up (WGCrewWorkSystem.Srd).
        EntityManager.System<WGCrewWorkSystem>().CancelWorker(uid);

        var ev = new WGCrewMemberDownEvent(uid, component.Group, component.Role, args.NewMobState == MobState.Dead, args.Origin);
        RaiseLocalEvent(uid, ref ev, true);
    }

    /// <summary>A zombie is no crewman: it leaves its crew and every crew role, and its work is cancelled.</summary>
    private void OnZombified(Entity<WGCrewComponent> ent, ref EntityZombifiedEvent args)
    {
        EntityManager.System<WGCrewWorkSystem>().CancelWorker(ent);

        var crewComponents = new List<IComponent>();
        foreach (var comp in EntityManager.GetComponents(ent))
        {
            if (comp.GetType().Namespace is { } ns
                && (ns.StartsWith("Content.Server._WG.NpcCrew") || ns.StartsWith("Content.Shared._WG.NpcCrew")))
                crewComponents.Add(comp);
        }

        foreach (var comp in crewComponents)
            RemComp(ent, comp);
    }

    private void OnSpawnPointMapInit(EntityUid uid, WGCrewSpawnPointComponent component, MapInitEvent args)
    {
        if (component.Spawned != null)
            return;

        component.Spawned = SpawnCrewman(component.Role, Transform(uid).Coordinates, component.Group);
    }

    /// <summary>Spawns one crewman of a role with its post at the coordinates. Null when the role is unknown.</summary>
    public EntityUid? SpawnCrewman(ProtoId<WGCrewRolePrototype> roleId, EntityCoordinates post, string group,
        ProtoId<StartingGearPrototype>? loadout = null, EntProtoId? body = null, string? name = null,
        ProtoId<WGCrewProfilePrototype>? profile = null)
    {
        if (!_prototypes.TryIndex(roleId, out var role))
        {
            Log.Error($"Unknown crew role {roleId}");
            return null;
        }

        if (loadout is { } gear && !_prototypes.HasIndex(gear))
            return null;
        EntityUid uid;
        if (body != null && !_prototypes.HasIndex<EntityPrototype>(body.Value))
            return null;
        if (loadout != null || body != null)
        {
            uid = EntityManager.CreateEntityUninitialized(body ?? role.Mob, post);
            // A profile's body is bare: the role's own parts come from its kit.
            if (body != null && role.Kit is { } kit && _prototypes.TryIndex<EntityPrototype>(kit, out var parts))
                EntityManager.AddComponents(uid, parts.Components);
            if (loadout is { } selected)
                EnsureComp<LoadoutComponent>(uid).StartingGear = new List<ProtoId<StartingGearPrototype>> { selected };
            EntityManager.InitializeAndStartEntity(uid);
        }
        else
            uid = Spawn(role.Mob, post);
        EntityManager.AddComponents(uid, role.Components);
        var crew = EnsureComp<WGCrewComponent>(uid);
        crew.Role = roleId;
        crew.Profile = profile;
        if (profile != null && _prototypes.TryIndex(profile.Value, out var profileProto))
            crew.VoidKit = loadout is { } worn && profileProto.VoidKits.TryGetValue(worn, out var own)
                ? own
                : profileProto.VoidKit;
        crew.Duty = role.Duty;
        EnsureComp<MobRulesComponent>(uid).Engagement = (MobEngagement) role.Engagement;
        crew.Group = group;
        crew.Post = post;
        var shipKit = EntityManager.System<WGCrewShipKitSystem>();
        if (shipKit.OnShip(post))
            shipKit.Dress(uid, profile);
        EntityManager.System<WGCrewEvaSystem>().FitSuitHelmet(uid);
        // A name given here replaces the body's before the title goes on and the card and records are written.
        if (name != null)
            _meta.SetEntityName(uid, name);
        // A post in vacuum, such as an open cockpit, is manned in a pressure suit whose tank never empties. A body
        // built immune, such as an automaton, needs none.
        if (post.EntityId is { Valid: true } deck && !EntityManager.System<MobEvaSystem>().IsImmune(uid)
            && TryComp<Robust.Shared.Map.Components.MapGridComponent>(deck, out var deckGrid)
            && !EntityManager.System<WGCrewPlannerSystem>().IsSafePost(deck,
                EntityManager.System<SharedMapSystem>().TileIndicesFor(deck, deckGrid, post), deckGrid))
            EntityManager.System<WGCrewEvaSystem>().GiveVoidKit(uid);
        Apply((uid, crew));
        _crewAccess.RegisterSpawnShip(uid);
        if (Transform(uid).GridUid is { } ship && !HasComp<Content.Shared._Mono.ShipRepair.Components.ShipRepairDataComponent>(ship))
            EntityManager.System<Content.Server._Mono.ShipRepair.ShipRepairSystem>().GenerateRepairData(ship);
        return uid;
    }

    /// <summary>Spawns every post of a plan as one crew. Returns the crew spawned.</summary>
    public List<EntityUid> SpawnCrew(IEnumerable<WGCrewPost> plan, string group)
    {
        var crew = new List<EntityUid>();
        foreach (var post in plan)
        {
            if (SpawnCrewman(post.Role, post.Coordinates, group) is { } uid)
                crew.Add(uid);
        }

        return crew;
    }

    /// <summary>Deletes every crewman of a group. Returns how many.</summary>
    public int ClearGroup(string group)
    {
        var count = 0;
        var query = EntityQueryEnumerator<WGCrewComponent>();
        while (query.MoveNext(out var uid, out var crew))
        {
            if (crew.Group != group)
                continue;

            QueueDel(uid);
            count++;
        }

        return count;
    }

    public void SetDuty(Entity<WGCrewComponent?> ent, string duty, [System.Runtime.CompilerServices.CallerMemberName] string caller = "")
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        if (_numob.Tracing && ent.Comp.Duty != duty)
            _numob.TraceNote(ent, "duty", $"{ent.Comp.Duty} -> {duty}, by {caller}");
        ent.Comp.Duty = duty;
        Apply((ent, ent.Comp));
    }

    /// <summary>
    /// Gives a crewman its standing post, or none, and applies it. The one writer of <see cref="WGCrewComponent.Post"/>
    /// after spawning: the post decides which ship is its and where its duty is worked, so it is an assignment and not
    /// a numob command. It is its numob leash home (<see cref="SyncHome"/>), which its tree walks back to through the
    /// docks. Duty, engagement and the like set beforehand are applied with it.
    /// </summary>
    public void SetPost(Entity<WGCrewComponent?> ent, EntityCoordinates? post)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.Post = post;
        // One spawned off any grid and then posted takes its first post's grid as home.
        if (ent.Comp.HomeShip == null && post is { } first && HasComp<MapGridComponent>(first.EntityId))
        {
            ent.Comp.HomeShip = first.EntityId;
            ent.Comp.HomeSpot = first;
        }
        Apply((ent, ent.Comp));
    }

    /// <summary>Sets the crewman's rule of engagement on numob's rules and applies it.</summary>
    public void SetEngagement(Entity<WGCrewComponent?> ent, MobEngagement engagement)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        EnsureComp<MobRulesComponent>(ent).Engagement = engagement;
        Apply((ent, ent.Comp));
    }

    /// <summary>Sets a rule of engagement given by a crew prototype or the setup window.</summary>
    public void SetEngagement(Entity<WGCrewComponent?> ent, WGCrewEngagement engagement)
    {
        SetEngagement(ent, (MobEngagement) engagement);
    }

    /// <summary>Makes the crewman's post its numob leash home, which its tree walks back to.</summary>
    public void SyncHome(EntityUid uid, WGCrewComponent crew)
    {
        if (crew.Post is not { } post || !post.IsValid(EntityManager) || !TryComp<MobLeashComponent>(uid, out var leash))
            return;

        leash.Home = post;
        leash.HomeGrid = _transform.GetGrid(post);
        // Home is the ship it spawned on: a post elsewhere still sends it back to it once it is cut off.
        if (HomeShip(uid, crew) is { } ship && leash.HomeGrid != ship && crew.HomeSpot is { } spot && spot.IsValid(EntityManager))
        {
            leash.Home = spot;
            leash.HomeGrid = ship;
        }
    }

    /// <summary>A command over, its post is home again: a move's point was home only while it lasted.</summary>
    private void OnCommandEnded(Entity<WGCrewComponent> ent, ref MobCommandEndedEvent args)
    {
        SyncHome(ent, ent.Comp);
    }

    /// <summary>Writes the component to the blackboard, replans, and titles the name once.</summary>
    public void Apply(Entity<WGCrewComponent> ent)
    {
        var (uid, crew) = ent;
        EnsureComp<AccessComponent>(uid);
        // Nobody plays an NPC, so its body never shows the disconnected-player sleep icon, alive or dead.
        RemComp<SSDIndicatorComponent>(uid);
        // Crews work and fight beside reactors with nothing but their jumpsuits; radiation passes them by.
        RemComp<RadiationReceiverComponent>(uid);
        // Who downs a crewman is reported, so a boarding party shares an encounter's reward.
        EnsureComp<KillTrackerComponent>(uid);
        // Their suit sensors are switched off, so a crew monitor shows players and not a sector's worth of NPCs. A
        // player who takes the suit can switch them back on.
        foreach (var worn in _inventory.GetHandOrInventoryEntities(uid))
        {
            if (TryComp<SuitSensorComponent>(worn, out var sensor) && sensor.Mode != SuitSensorMode.SensorOff)
                _suitSensors.SetSensor((worn, sensor), SuitSensorMode.SensorOff);
        }
        EntityManager.System<WGCrewEscortSystem>().Invalidate();
        // Its crew and post make its numob group key; move it to it now rather than at the next refresh.
        _groups.Refresh(uid);
        // Its skill, kit and engagement, which a spawner may have just set, are numob traits and values.
        _numob.ReapplyTraits(uid);
        SyncHome(uid, crew);

        if (TryComp<HTNComponent>(uid, out var htn))
        {
            _npc.SetBlackboard(uid, "NavAccess", true, htn);
            _npc.SetBlackboard(uid, "NavShove", true, htn);
            _npc.SetBlackboard(uid, DutyKey, crew.Duty, htn);
            _npc.SetBlackboard(uid, PostRangeKey, crew.PostRange, htn);
            // The same post again (an engagement change re-applies it) keeps whether it has reached it.
            if (crew.Post is { } post && crew.PostReached
                && htn.Blackboard.TryGetValue<EntityCoordinates>(PostKey, out var current, EntityManager) && current.Equals(post))
                _npc.SetBlackboard(uid, PostLeaveRangeKey, Math.Max(crew.PostLeaveRange, crew.PostRange), htn);
            else if (crew.Post is { } newPost)
                WritePostPoint(uid, crew, htn, newPost);
            else
                htn.Blackboard.Remove<EntityCoordinates>(PostKey);

            _htn.Replan(htn);
        }

        if (crew.Titled || Title((uid, crew)) is not { } title)
            return;

        _meta.SetEntityName(uid, Loc.GetString("wg-crew-name-format",
            ("title", title),
            ("name", Name(uid))));
        crew.Titled = true;
    }

    /// <summary>A crewman's title: the profile's for the role when it names one, else the role's own; null without a role.</summary>
    public string? Title(Entity<WGCrewComponent> ent)
    {
        var crew = ent.Comp;
        if (crew.Role is not { } roleId || !_prototypes.TryIndex(roleId, out var role))
            return null;

        if (crew.Profile is { } profileId && _prototypes.TryIndex(profileId, out var profile) && profile.Titles.TryGetValue(roleId, out var custom))
            return Loc.GetString(custom);

        return Loc.GetString(role.Title);
    }
}
