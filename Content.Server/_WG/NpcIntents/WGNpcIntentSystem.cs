using Content.Server._WG.Numob;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.NpcIntents;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcIntents;

/// <summary>
/// Decides how an NPC's fight with a player ends. It rolls an endpoint from the NPC's set when it picks a target, and
/// stops the NPC attacking a downed target (by putting them on its ignore list), takes what the endpoint calls for and
/// walks off. Whoever it has finished with is left alone for the set's cooldown, unless they hit it.
/// </summary>
public sealed partial class WGNpcIntentSystem : EntitySystem, IMobJob
{
    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGNpcIntentPhase>();

    int IMobJob.Priority => 100;
    string IMobJob.JobName => "Intent";
    MobJobCategory IMobJob.Category => MobJobCategory.Emergency;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => TreeStage(mob).ToString();

    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGNpcIntentComponent>(mob)?.Revision ?? 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = null;
        return Goal(mob, out goal);
    }

    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage is nameof(WGNpcIntentPhase.Warning) or nameof(WGNpcIntentPhase.Demanding);

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        switch (stage)
        {
            // Stands with its weapon on the target until the hold-up or the warning is answered or runs out.
            case nameof(WGNpcIntentPhase.Demanding):
            case nameof(WGNpcIntentPhase.Warning):
                return Phase(mob) is WGNpcIntentPhase.Demanding or WGNpcIntentPhase.Warning
                    ? HTNOperatorStatus.Continuing
                    : HTNOperatorStatus.Finished;
            case nameof(WGNpcIntentPhase.Taking):
                Take(mob);
                // It stands over the victim until the wind-up lands or breaks, and through the wait before the next.
                if (Harvesting(mob))
                    return HTNOperatorStatus.Continuing;
                break;
        }

        return HTNOperatorStatus.Finished;
    }

    void IMobJob.GoalStarted(EntityUid mob)
    {
        if (TryComp(mob, out WGNpcIntentComponent? comp))
            comp.WalkPhase = comp.Phase;
    }

    // A walk off that ended, there or not, finished or cut off, is not started again.
    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        if (!TryComp(mob, out WGNpcIntentComponent? comp))
            return;

        if (comp.WalkPhase == WGNpcIntentPhase.Leaving && comp.Phase == WGNpcIntentPhase.Leaving)
            comp.WalkedOff = true;

        comp.WalkPhase = WGNpcIntentPhase.None;
        _jobs.Invalidate(mob);
    }

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobSensesSystem _senses = default!;

    /// <summary>The <see cref="MobAggroSystem"/> owner of the hostility a refused hold-up or warning gives the NPC.</summary>
    public const string AggroOwner = "npc-intent";

    /// <summary>The <see cref="MobCommandSystem"/> issuer of an NPC's walk to its victim and off.</summary>
    public const string CommandIssuer = "npc-intent";
    [Dependency] private RotateToFaceSystem _rotate = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private WoundDamageRoutingSystem _wounds = default!;

    /// <summary>How often the engagements are checked.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.25);

    /// <summary>How long a fight may go on without its target in sight before it counts as lost.</summary>
    private static readonly TimeSpan LostAfter = TimeSpan.FromSeconds(15);

    /// <summary>A gang forms from NPCs of the same set this close to the one that picks a target.</summary>
    private const float GangRange = 12f;

    /// <summary>A fight further apart than this is lost at once.</summary>
    private const float LostRange = 40f;

    /// <summary>A boarder counts a blow to one of its crew for this long.</summary>
    private static readonly TimeSpan GrudgeTime = TimeSpan.FromSeconds(90);

    private TimeSpan _next;

    /// <summary>Who has hit a boarding party, by crew group, until when.</summary>
    private readonly Dictionary<string, Dictionary<EntityUid, TimeSpan>> _grudges = new();

    private readonly List<EntityUid> _scratch = new();
    private readonly HashSet<Entity<WGNpcIntentComponent>> _gang = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        // Before the wound system cancels the hit and loses who threw it.
        SubscribeLocalEvent<WGNpcIntentComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGNpcIntentComponent, BeforeDamageChangedEvent>(OnBeforeDamage,
            before: new[] { typeof(WoundDamageRoutingSystem) });
        SubscribeLocalEvent<WGNpcIntentComponent, AttackAttemptEvent>(OnAttackAttempt);
        SubscribeLocalEvent<WGNpcIntentComponent, ShotAttemptedEvent>(OnShotAttempted);
        SubscribeLocalEvent<WGNpcIntentComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGNpcIntentComponent, DisarmedEvent>(OnShoved);
        SubscribeLocalEvent<WGNpcIntentComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGNpcIntentComponent, GetVerbsEvent<InteractionVerb>>(OnVerbs);
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudgeHostile);
    }

    /// <summary>Puts the NPC's hostiles through numob's rules, so its hold-fire reaches numob's senses.</summary>
    private void OnStartup(Entity<WGNpcIntentComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<MobRulesComponent>(ent);
    }

    /// <summary>
    /// Numob leaves be whoever the NPC holds its fire on (<see cref="HoldsFireOn"/>), and watches without fighting
    /// whoever it holds up or warns off (<see cref="HoldsUp"/>).
    /// </summary>
    private void OnJudgeHostile(ref MobJudgeHostileEvent args)
    {
        if (args.Verdict == MobVerdict.Ignore)
            return;

        if (HoldsFireOn(args.Mob, args.Target))
            args.Rule(MobVerdict.Ignore);
        else if (HoldsUp(args.Mob, args.Target))
            args.Rule(MobVerdict.Hold);
    }

    /// <summary>Whether the NPC has its weapon on the target for a hold-up or a warning, and so does not fight them yet.</summary>
    public bool HoldsUp(EntityUid npc, EntityUid target)
    {
        return TryComp(npc, out WGNpcIntentComponent? comp) && comp.Target == target
            && comp.Phase is WGNpcIntentPhase.Demanding or WGNpcIntentPhase.Warning;
    }

    /// <summary>
    /// Whether numob's senses judge the NPC's hostiles, so its verdicts hold its fire. Any other brain is held off by
    /// the faction ignore list.
    /// </summary>
    private bool Judged(EntityUid npc) => HasComp<MobSensesComponent>(npc);

    /// <summary>Whether a body is down: not alive, or not on its feet in the medical sense.</summary>
    public bool IsDowned(EntityUid body) => _numob.IsDowned(body);

    /// <summary>
    /// The phase as the intent tree's job: None for a brain without the tree, in the fight itself and once the walk off
    /// has ended, so a job branch never stands in for the brain's own fighting and idling.
    /// </summary>
    private WGNpcIntentPhase TreeStage(EntityUid npc)
    {
        if (!TryComp(npc, out WGNpcIntentComponent? comp) || !comp.Holds)
            return WGNpcIntentPhase.None;

        return comp.Phase switch
        {
            WGNpcIntentPhase.Fighting => WGNpcIntentPhase.None,
            WGNpcIntentPhase.Leaving when comp.WalkedOff => WGNpcIntentPhase.None,
            var phase => phase,
        };
    }

    /// <summary>Where an NPC is in its engagement, or None with none on.</summary>
    public WGNpcIntentPhase Phase(EntityUid npc)
    {
        return TryComp(npc, out WGNpcIntentComponent? comp) ? comp.Phase : WGNpcIntentPhase.None;
    }

    /// <summary>
    /// Where the intent tree walks an NPC for its phase: up to the one it downed, or off once it is done with them,
    /// until that walk has ended.
    /// </summary>
    public bool Goal(EntityUid npc, out EntityCoordinates coordinates)
    {
        coordinates = default;
        if (!TryComp(npc, out WGNpcIntentComponent? comp))
            return false;

        switch (comp.Phase)
        {
            case WGNpcIntentPhase.Taking when comp.Target is { } victim && !TerminatingOrDeleted(victim):
                coordinates = new EntityCoordinates(victim, Vector2.Zero);
                return true;
            case WGNpcIntentPhase.Leaving when comp.LeaveTo is { } to && !comp.WalkedOff:
                coordinates = to;
                return true;
        }

        return false;
    }

    /// <summary>Whether the intent tree is doing an NPC's walking and taking: its brain has the tree and is awake.</summary>
    private bool TreeRuns(Entity<WGNpcIntentComponent> ent)
    {
        return ent.Comp.Holds && TryComp(ent, out HTNComponent? htn) && htn.Enabled && _npc.IsAwake(ent, htn);
    }

    /// <summary>
    /// Starts an NPC walking for its phase: the intent tree walks a brain that has it, and a command (without
    /// fighting, for the phase's time) any other whose tree takes commands. One whose tree takes none stays put.
    /// </summary>
    private void Walk(Entity<WGNpcIntentComponent> ent, EntityCoordinates to, float seconds)
    {
        _jobs.Invalidate(ent);
        if (!ent.Comp.Holds)
        {
            _commands.Command(ent, MobCommand.MoveTo(to, fight: false,
                duration: TimeSpan.FromSeconds(seconds), issuer: CommandIssuer));
        }
        else if (TryComp(ent, out HTNComponent? htn))
            _htn.Replan(htn);
    }

    /// <summary>Whether an NPC is currently leaving a target alone.</summary>
    public bool InCooldown(EntityUid npc, EntityUid target)
    {
        return TryComp(npc, out WGNpcIntentComponent? comp)
               && comp.Cooldowns.TryGetValue(target, out var until) && _timing.CurTime < until;
    }

    /// <summary>Takes a target off those an NPC has finished with, because it has been forced to fight them again.</summary>
    public void Provoked(EntityUid npc, EntityUid by)
    {
        if (TryComp(npc, out WGNpcIntentComponent? comp) && comp.Cooldowns.Remove(by))
            _factions.UnignoreEntity(npc, by);
    }

    /// <summary>
    /// Whether a crewman keeps its fire from a target: one it has finished with, or, for a boarder aboard a ship that
    /// is not its own, anyone who has not hit its party.
    /// </summary>
    public bool HoldsFireOn(EntityUid npc, EntityUid target)
    {
        if (!TryComp(npc, out WGNpcIntentComponent? comp))
            return false;

        if (comp.Cooldowns.ContainsKey(target))
            return true;

        return comp.Boarder && IsBoarding(npc) && !HasGrudge(npc, target);
    }

    /// <summary>Whether the NPC stands off its group's home grid, aboard someone else's.</summary>
    private bool IsBoarding(EntityUid npc)
    {
        if (!_groups.TryGetKey(npc, out var key) || Transform(npc).GridUid is not { } grid)
            return false;

        return key.Grid.IsValid() && key.Grid != grid;
    }

    private bool HasGrudge(EntityUid npc, EntityUid target)
    {
        if (!_groups.TryGetKey(npc, out var key) || !_grudges.TryGetValue(key.Name, out var group))
            return false;

        return group.TryGetValue(target, out var until) && _timing.CurTime < until;
    }

    private void OnBeforeDamage(Entity<WGNpcIntentComponent> ent, ref BeforeDamageChangedEvent args)
    {
        // The wound system's routed pass raises this again for the same hit.
        if (args.Cancelled || _wounds.IsRouting(ent) || !args.Damage.AnyPositive() || !_mobState.IsAlive(ent))
            return;

        if (!_numob.TryAttacker(ent.Owner, args.Origin, out var attacker))
            return;

        if (ent.Comp.Boarder && _groups.TryGetKey(ent, out var key))
        {
            if (!_grudges.TryGetValue(key.Name, out var group))
                _grudges[key.Name] = group = new Dictionary<EntityUid, TimeSpan>();
            group[attacker] = _timing.CurTime + GrudgeTime;
        }

        // Hitting one it has finished with, or one it holds up, starts the fight.
        if (ent.Comp.Cooldowns.Remove(attacker))
            _factions.UnignoreEntity(ent.Owner, attacker);

        if (ent.Comp.Phase is WGNpcIntentPhase.Demanding or WGNpcIntentPhase.Warning && ent.Comp.Target == attacker)
            Refuse(ent);
    }

    private void OnAttackAttempt(Entity<WGNpcIntentComponent> ent, ref AttackAttemptEvent args)
    {
        if (args.Target is { } target && Spares(ent.Comp) && IsDowned(target))
            args.Cancel();
    }

    private void OnShotAttempted(Entity<WGNpcIntentComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Used.Comp.Target is { } target && Spares(ent.Comp) && IsDowned(target))
            args.Cancel();
    }

    /// <summary>Whether this NPC never finishes off a downed target.</summary>
    private static bool Spares(WGNpcIntentComponent comp) => comp.Active != WGNpcIntentKind.Lethal;

    private void OnMobState(Entity<WGNpcIntentComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Reset(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Interval;

        var query = EntityQueryEnumerator<WGNpcIntentComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!_mobState.IsAlive(uid))
                continue;

            ExpireCooldowns((uid, comp), now);
            Tick((uid, comp), xform, now);
        }

        if (_grudges.Count > 0)
            ExpireGrudges(now);
    }

    private void ExpireCooldowns(Entity<WGNpcIntentComponent> ent, TimeSpan now)
    {
        if (ent.Comp.Cooldowns.Count == 0)
            return;

        _scratch.Clear();
        foreach (var (target, until) in ent.Comp.Cooldowns)
        {
            if (now >= until || TerminatingOrDeleted(target))
                _scratch.Add(target);
        }

        foreach (var target in _scratch)
        {
            ent.Comp.Cooldowns.Remove(target);
            _factions.UnignoreEntity(ent.Owner, target);
        }
    }

    private void ExpireGrudges(TimeSpan now)
    {
        foreach (var group in _grudges.Values)
        {
            _scratch.Clear();
            foreach (var (target, until) in group)
            {
                if (now >= until || TerminatingOrDeleted(target))
                    _scratch.Add(target);
            }

            foreach (var target in _scratch)
            {
                group.Remove(target);
            }
        }
    }

    private void Tick(Entity<WGNpcIntentComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var comp = ent.Comp;
        if (comp.Phase != WGNpcIntentPhase.None && comp.Phase != WGNpcIntentPhase.Leaving
            && (comp.Target is not { } held || TerminatingOrDeleted(held)))
        {
            Reset(ent);
            return;
        }

        switch (comp.Phase)
        {
            case WGNpcIntentPhase.None:
                Look(ent, xform);
                break;
            case WGNpcIntentPhase.Demanding:
                TickDemand(ent, now);
                break;
            case WGNpcIntentPhase.Warning:
                TickWarning(ent, now);
                break;
            case WGNpcIntentPhase.Fighting:
                TickFight(ent, xform, now);
                break;
            case WGNpcIntentPhase.Taking:
                TickTaking(ent, now);
                break;
            case WGNpcIntentPhase.Leaving:
                if (now >= comp.PhaseEnd)
                    Reset(ent);
                break;
        }
    }

    /// <summary>
    /// Picks up a new engagement: from the hostile its numob senses picked (or, without numob, whom its brain fights),
    /// or, for a holder or one that warns off, whom it can see.
    /// </summary>
    private void Look(Entity<WGNpcIntentComponent> ent, TransformComponent xform)
    {
        var comp = ent.Comp;
        var target = _senses.Sense(ent) is { } senses ? senses.Hostile : CombatTarget(ent);

        if (target is { } fighting && !Candidate(ent, fighting, requireSight: false))
            target = null;

        if (target == null && (comp.Holds || WarnsOff(comp)))
            target = Spot(ent);

        if (target is not { } mark)
            return;

        var kind = Roll(comp, comp.Holds);
        Begin(ent, mark, kind);
        Recruit(ent, mark, kind);
    }

    /// <summary>Whom a brain without numob senses, such as a squatter's, is fighting.</summary>
    private EntityUid? CombatTarget(EntityUid npc)
    {
        if (TryComp(npc, out NPCMeleeCombatComponent? melee))
            return melee.Target;

        return TryComp(npc, out NPCRangedCombatComponent? ranged) ? ranged.Target : null;
    }

    private bool WarnsOff(WGNpcIntentComponent comp)
    {
        foreach (var choice in _proto.Index(comp.Set).Intents)
        {
            if (choice.Kind == WGNpcIntentKind.WarnOff)
                return true;
        }

        return false;
    }

    /// <summary>The nearest hostile player in plain sight that it has not finished with.</summary>
    private EntityUid? Spot(Entity<WGNpcIntentComponent> ent)
    {
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        var here = _transform.GetWorldPosition(ent);
        var seeker = new Entity<NpcFactionMemberComponent?, FactionExceptionComponent?>(ent, null, null);

        foreach (var hostile in _factions.GetNearbyHostiles(seeker, ent.Comp.SightRange))
        {
            if (!Candidate(ent, hostile, requireSight: true))
                continue;

            var distance = Vector2.Distance(here, _transform.GetWorldPosition(hostile));
            if (distance >= bestDistance)
                continue;

            best = hostile;
            bestDistance = distance;
        }

        return best;
    }

    private bool Candidate(Entity<WGNpcIntentComponent> ent, EntityUid target, bool requireSight)
    {
        if (target == ent.Owner || TerminatingOrDeleted(target) || !HasComp<MobStateComponent>(target)
            || IsDowned(target) || ent.Comp.Cooldowns.ContainsKey(target) || _factions.IsIgnored(ent.Owner, target))
            return false;

        if (ent.Comp.PlayersOnly && requireSight && !HasComp<ActorComponent>(target))
            return false;

        return !requireSight || _interaction.InRangeUnobstructed(ent.Owner, target, ent.Comp.SightRange, CollisionGroup.Opaque);
    }

    /// <summary>Rolls an endpoint from the set; a hold-up is only an option for a brain that can hold.</summary>
    private WGNpcIntentKind Roll(WGNpcIntentComponent comp, bool held)
    {
        var set = _proto.Index(comp.Set);
        var total = 0f;
        foreach (var choice in set.Intents)
        {
            if (Allowed(choice.Kind, held))
                total += choice.Weight;
        }

        if (total <= 0f)
            return set.Refusal;

        var roll = _random.NextFloat() * total;
        foreach (var choice in set.Intents)
        {
            if (!Allowed(choice.Kind, held))
                continue;

            roll -= choice.Weight;
            if (roll <= 0f)
                return choice.Kind;
        }

        return set.Refusal;
    }

    private static bool Allowed(WGNpcIntentKind kind, bool held) => kind != WGNpcIntentKind.HoldUp || held;

    /// <summary>Starts an engagement with a target and an endpoint.</summary>
    public void Begin(Entity<WGNpcIntentComponent> ent, EntityUid target, WGNpcIntentKind kind)
    {
        var comp = ent.Comp;
        if (comp.Phase != WGNpcIntentPhase.None)
            Reset(ent);

        var now = _timing.CurTime;
        var set = _proto.Index(comp.Set);

        comp.Active = kind;
        comp.Revision++;
        _jobs.Invalidate(ent);
        comp.Target = target;
        comp.Started = now;
        comp.LastSeen = now;
        comp.Paid = 0;
        comp.SecondShot = false;

        switch (kind)
        {
            case WGNpcIntentKind.HoldUp when comp.Holds:
                comp.Demand = _random.Next(set.DemandMin, set.DemandMax + 1);
                comp.Phase = WGNpcIntentPhase.Demanding;
                comp.PhaseEnd = now + TimeSpan.FromSeconds(set.DemandSeconds);
                Hold(ent, target);
                Say(ent, set.DemandLines, ("amount", comp.Demand));
                break;
            case WGNpcIntentKind.WarnOff:
                comp.Phase = WGNpcIntentPhase.Warning;
                comp.PhaseEnd = now + TimeSpan.FromSeconds(set.WarnSeconds);
                Hold(ent, target);
                Say(ent, set.WarnLines);
                FireWarning(ent, target);
                break;
            default:
                comp.Phase = WGNpcIntentPhase.Fighting;
                break;
        }
    }

    /// <summary>Has the NPC's gang-mates take up the same endpoint against the same target.</summary>
    private void Recruit(Entity<WGNpcIntentComponent> leader, EntityUid target, WGNpcIntentKind kind)
    {
        _gang.Clear();
        _lookup.GetEntitiesInRange(Transform(leader).Coordinates, GangRange, _gang);
        foreach (var mate in _gang)
        {
            if (mate.Owner == leader.Owner || mate.Comp.Set != leader.Comp.Set || mate.Comp.Phase != WGNpcIntentPhase.None
                || !_mobState.IsAlive(mate) || !Candidate(mate, target, requireSight: false))
                continue;

            mate.Comp.Follower = true;
            Begin(mate, target, kind);
            mate.Comp.Demand = leader.Comp.Demand;
        }
    }

    private void TickFight(Entity<WGNpcIntentComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var comp = ent.Comp;
        var target = comp.Target!.Value;
        var kind = comp.Active ?? WGNpcIntentKind.Lethal;

        if (_mobState.IsDead(target))
        {
            Reset(ent);
            return;
        }

        var there = Transform(target);
        var distance = there.MapID == xform.MapID
            ? Vector2.Distance(_transform.GetWorldPosition(xform), _transform.GetWorldPosition(there))
            : float.MaxValue;
        if (distance <= LostRange && _interaction.InRangeUnobstructed(ent.Owner, target, 14f, CollisionGroup.Opaque))
            comp.LastSeen = now;

        // It lost them, or, warning them off, they have gone.
        var gone = kind == WGNpcIntentKind.WarnOff && distance > _proto.Index(comp.Set).WarnRange;
        if (distance > LostRange || gone || now - comp.LastSeen > LostAfter)
        {
            if (gone)
                Say(ent, _proto.Index(comp.Set).WarnOffLines);
            if (gone || kind != WGNpcIntentKind.Lethal)
                Spare(ent, target);
            Reset(ent);
            return;
        }

        if (kind == WGNpcIntentKind.Lethal || !IsDowned(target))
            return;

        Down(ent, target);
    }

    /// <summary>The target is down: stop, take what the endpoint calls for and go.</summary>
    private void Down(Entity<WGNpcIntentComponent> ent, EntityUid target)
    {
        var comp = ent.Comp;
        var set = _proto.Index(comp.Set);
        var now = _timing.CurTime;

        Spare(ent, target);

        switch (comp.Active)
        {
            case WGNpcIntentKind.Mug or WGNpcIntentKind.Harvest when !comp.Follower:
                comp.Phase = WGNpcIntentPhase.Taking;
                comp.PhaseEnd = now + TimeSpan.FromSeconds(comp.TakeSeconds);
                if (comp.Active == WGNpcIntentKind.Harvest)
                    Say(ent, set.HarvestStartLines);
                Walk(ent, new EntityCoordinates(target, Vector2.Zero), comp.TakeSeconds);
                break;
            case WGNpcIntentKind.BeatDown:
                if (!comp.Follower)
                    Say(ent, set.BeatLines);
                Leave(ent);
                break;
            case WGNpcIntentKind.WarnOff:
                Say(ent, set.WarnOffLines);
                Leave(ent);
                break;
            default:
                Leave(ent);
                break;
        }
    }

    /// <summary>Stops the NPC attacking a target and leaves them be for the set's cooldown.</summary>
    private void Spare(Entity<WGNpcIntentComponent> ent, EntityUid target)
    {
        var set = _proto.Index(ent.Comp.Set);
        ent.Comp.Cooldowns[target] = _timing.CurTime + TimeSpan.FromSeconds(set.Cooldown);
        // The ignore keeps any brain off them, numob's too (HoldsFireOn), whatever hostility outlasts the claim.
        _factions.IgnoreEntity(ent.Owner, target);
        _aggro.Release(ent.Owner, target, AggroOwner);
        Rethink(ent);
    }

    /// <summary>
    /// Has the NPC drop its plan at once: numob senses again first, so a verdict that changed reaches its pick of
    /// hostile; any other brain replans.
    /// </summary>
    private void Rethink(EntityUid npc)
    {
        if (Judged(npc))
            _senses.Rethink(npc);
        else if (TryComp(npc, out HTNComponent? htn))
            _htn.Replan(htn);
    }

    /// <summary>
    /// Has the NPC stop fighting a target and aim at them, by the phase the caller set: numob holds them through
    /// <see cref="HoldsUp"/>, any other brain ignores them. A brain with the intent tree stands still for it (its
    /// Demanding and Warning steps).
    /// </summary>
    private void Hold(Entity<WGNpcIntentComponent> ent, EntityUid target)
    {
        if (!Judged(ent))
            _factions.IgnoreEntity(ent.Owner, target);
        _aggro.Release(ent.Owner, target, AggroOwner);
        Rethink(ent);
        _combat.SetInCombatMode(ent, true);
    }

    /// <summary>Has a brain that was standing for a hold-up or a warning plan again at once.</summary>
    private void ReleaseHold(EntityUid npc)
    {
        Rethink(npc);
    }

    /// <summary>The hold-up or warning failed: the target fights, and the NPC answers with its refusal endpoint.</summary>
    public void Refuse(Entity<WGNpcIntentComponent> ent)
    {
        var comp = ent.Comp;
        var set = _proto.Index(comp.Set);
        var target = comp.Target;

        ReleaseHold(ent);
        if (target is { } mark)
            _factions.UnignoreEntity(ent.Owner, mark);

        if (!comp.Follower)
            Say(ent, set.RefusedLines);

        var next = comp.Active == WGNpcIntentKind.WarnOff ? WGNpcIntentKind.BeatDown : set.Refusal;
        comp.Active = next;
        comp.Phase = WGNpcIntentPhase.Fighting;
        _jobs.Invalidate(ent);
        comp.LastSeen = _timing.CurTime;

        if (target is { } enemy)
            _aggro.Claim(ent.Owner, enemy, AggroOwner);

        // The rest of the gang that was holding the same target takes the fight up too.
        var query = EntityQueryEnumerator<WGNpcIntentComponent>();
        while (query.MoveNext(out var uid, out var other))
        {
            if (uid == ent.Owner || other.Target != target || other.Phase is not (WGNpcIntentPhase.Demanding or WGNpcIntentPhase.Warning))
                continue;

            ReleaseHold(uid);
            if (target is { } t)
            {
                _factions.UnignoreEntity(uid, t);
                _aggro.Claim(uid, t, AggroOwner);
            }

            other.Active = next;
            other.Phase = WGNpcIntentPhase.Fighting;
            _jobs.Invalidate(uid);
            other.LastSeen = _timing.CurTime;
        }
    }

    /// <summary>Walks the NPC off and leaves it a while to get clear.</summary>
    private void Leave(Entity<WGNpcIntentComponent> ent)
    {
        var comp = ent.Comp;
        comp.Phase = WGNpcIntentPhase.Leaving;
        comp.WindupEnd = null;
        comp.NextTry = null;
        comp.PhaseEnd = _timing.CurTime + TimeSpan.FromSeconds(comp.LeaveSeconds);
        ReleaseHold(ent);
        _combat.SetInCombatMode(ent, false);

        var xform = Transform(ent);
        var away = new Vector2(_random.NextFloat(-1f, 1f), _random.NextFloat(-1f, 1f));
        if (comp.Target is { } target && !TerminatingOrDeleted(target) && Transform(target).MapID == xform.MapID)
            away = _transform.GetWorldPosition(xform) - _transform.GetWorldPosition(target);

        if (away.LengthSquared() < 0.01f)
            away = Vector2.UnitX;

        var destination = _transform.GetWorldPosition(xform) + Vector2.Normalize(away) * comp.LeaveDistance;
        comp.LeaveTo = _transform.ToCoordinates(xform.ParentUid, new MapCoordinates(destination, xform.MapID));
        comp.WalkedOff = false;
        Walk(ent, comp.LeaveTo.Value, comp.LeaveSeconds);
    }

    /// <summary>Ends an engagement and lets the brain go back to what it was doing.</summary>
    private void Reset(Entity<WGNpcIntentComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Phase is WGNpcIntentPhase.Demanding or WGNpcIntentPhase.Warning)
        {
            ReleaseHold(ent);
            if (comp.Target is { } held && !comp.Cooldowns.ContainsKey(held))
                _factions.UnignoreEntity(ent.Owner, held);
        }

        // The take's walk to the victim is a command too, so it goes whether or not a leave was set.
        _commands.Clear(ent, CommandIssuer);

        comp.LeaveTo = null;
        comp.Revision++;
        _jobs.Invalidate(ent);
        comp.WalkPhase = WGNpcIntentPhase.None;
        comp.WalkedOff = false;
        comp.Phase = WGNpcIntentPhase.None;
        comp.Active = null;
        comp.Target = null;
        comp.Follower = false;
        comp.Paid = 0;
        comp.WindupEnd = null;
        comp.NextTry = null;
        comp.Tries = 0;
    }

    private void Speak(EntityUid npc, List<LocId> lines, params (string, object)[] args)
    {
        if (lines.Count == 0)
            return;

        var message = Loc.GetString(_random.Pick(lines), args);
        _chat.TrySendInGameICMessage(npc, message, InGameICChatType.Speak, hideChat: false, hideLog: true,
            ignoreActionBlocker: true);
    }

    private void Say(Entity<WGNpcIntentComponent> ent, List<LocId> lines, params (string, object)[] args)
    {
        if (!ent.Comp.Follower)
            Speak(ent.Owner, lines, args);
    }
}
