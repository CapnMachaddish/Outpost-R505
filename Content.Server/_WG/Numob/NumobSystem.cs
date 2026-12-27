using System.Numerics;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob.Ship;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Performance;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Zombies;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Content.Server.Destructible;
using Robust.Shared.Prototypes;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared.NPC;
using Robust.Shared.Timing;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._WG.Numob;

/// <summary>Takes mobs onto numob as they spawn, applies mob traits and holds helpers for reach and the leash.</summary>
public sealed partial class NumobSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobAreaSystem _area = default!;
    [Dependency] private MobPatrolSystem _patrol = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private MobNavigationSystem _navigation = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private MobFamilySystem _family = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private Content.Server.Atmos.EntitySystems.AtmosphereSystem _atmos = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private RotateToFaceSystem _rotate = default!;
    [Dependency] private SharedMeleeWeaponSystem _meleeWeapon = default!;
    [Dependency] private MobAidSystem _aid = default!;
    [Dependency] private MobEvaGearSystem _gear = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobDoorSystem _doors = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private Content.Server.NPC.Systems.NPCSteeringSystem _steering = default!;

    /// <summary>The HTN root task a mob runs when neither it nor its family names one.</summary>
    public static readonly ProtoId<HTNCompoundPrototype> DefaultRoot = "WGNumobCompound";

    private const string VisionKey = NumobBlackboard.VisionRadius;
    private const string AggroVisionKey = NumobBlackboard.AggroVisionRadius;
    private const int MaxHolderDepth = 3;

    /// <summary>The registered name of <see cref="MobInventoryComponent"/>, which the traits never take off.</summary>
    private string _inventoryName = default!;

    private readonly Dictionary<string, TraitPlan> _plans = new();
    private readonly List<ProtoId<MobTraitPrototype>> _collected = new();

    /// <summary>Whether numob takes the mobs that spawn now, from its cvar.</summary>
    public bool Enabled { get; private set; }

    /// <summary>Blackboard key that lets the planner stop once it lands on the running plan's branch.</summary>
    public const string PlanEarlyExitKey = "WGPlanEarlyExit";

    private bool _planEarlyExit;
    private bool _decisionLog;
    private float _shipSearch;

    private const float StuckChecks = 4f;

    /// <summary>How far past its melee range a swing may plan (<see cref="NumobBlackboard.MeleeSwingRange"/>).</summary>
    private const float MeleeSwingMargin = 0.1f;

    /// <summary>Most rethinks replanned in one tick; the rest carry over to the next.</summary>
    private const int MaxRethinks = 8;

    /// <summary>Ticks between two looks at what a mob's paths may cross.</summary>
    private const int PathRuleTicks = 3;

    /// <summary>A rethink whose sense pass hasn't come by then replans anyway.</summary>
    private static readonly TimeSpan RethinkWait = TimeSpan.FromSeconds(0.5);

    /// <summary>The least time between the thinks a low energy mob is given on arriving.</summary>
    private static readonly TimeSpan ArrivedThinkGap = TimeSpan.FromSeconds(0.25);

    private EntityQuery<MobSensesComponent> _sensesQuery;

    /// <summary>How many living mobs run numob.</summary>
    public new int Count { get; private set; }

    /// <summary>
    /// Whether any numob work is needed: at least one living mob runs it, with the cvar on or in a family that
    /// always does. Only active mobs carry the trait components the other numob systems act on.
    /// </summary>
    public bool Running => Count > 0;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ =>
        {
            _steering.ClearMobSteering();
        });

        SubscribeLocalEvent<NumobComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<NumobComponent, MapInitEvent>(OnMapInit);
        InitializeRestraints();
        SubscribeLocalEvent<NumobComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<NumobComponent, EntityZombifiedEvent>(OnZombified);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        InitializeStats();
        InitializeDifficulty();
        InitializeTrace();

        Subs.CVar(_cfg, NumobCVars.NumobPlanEarlyExit, OnPlanEarlyExitChanged, true);
        Subs.CVar(_cfg, NumobCVars.NumobIdleMode, SetIdleMode, true);
        Subs.CVar(_cfg, NumobCVars.NumobLowPowerBudget, value => _lowPowerBudget = value, true);
        Subs.CVar(_cfg, NumobCVars.NumobShipSearch, value => _shipSearch = value, true);

        // Read as each mob spawns: switching it leaves the mobs already spawned as they are.
        Subs.CVar(_cfg, NumobCVars.NumobEnabled, enabled => Enabled = enabled, true);
        Subs.CVar(_cfg, NumobCVars.NumobDecisionLog, value => _decisionLog = value, true);

        // Rethinks from this tick's sense passes replan before the NPCs plan.
        UpdatesAfter.Add(typeof(MobSensesSystem));
        UpdatesBefore.Add(typeof(NPCSystem));

        _sensesQuery = GetEntityQuery<MobSensesComponent>();
    }

    /// <summary>Sets or clears the planner's early exit on every live mob.</summary>
    private void OnPlanEarlyExitChanged(bool value)
    {
        _planEarlyExit = value;
        var query = EntityQueryEnumerator<NumobComponent, HTNComponent>();
        while (query.MoveNext(out _, out var ai, out var htn))
        {
            if (ai.Live)
                SetPlanEarlyExit(htn, value);
        }
    }

    private static void SetPlanEarlyExit(HTNComponent htn, bool value)
    {
        if (value)
            htn.Blackboard.SetValue(PlanEarlyExitKey, true);
        else
            htn.Blackboard.Remove<bool>(PlanEarlyExitKey);
    }

    /// <summary>A mob that loses Numob drops its traits and goes back to its prototype's root task.</summary>
    private void OnShutdown(Entity<NumobComponent> ent, ref ComponentShutdown args)
    {
        SetLive(ent, false);
        if (TerminatingOrDeleted(ent))
            return;

        if (TryComp<HTNComponent>(ent, out var htn))
        {
            htn.Blackboard.Remove<bool>(PathfindingSystem.WgAvoidHazardsKey);
            htn.Blackboard.Remove<bool>(PathfindingSystem.WgSealedDoorsKey);
            htn.Blackboard.Remove<bool>(PathfindingSystem.WgSpaceKey);
            SetPlanEarlyExit(htn, false);
            RestoreVision(ent, htn);
            RestoreDoorUse(ent, htn);
            if (ent.Comp.ActiveRoot != null
                && !ent.Comp.KeptRoot
                && PrototypeRoot(ent) is { } original)
                SetRoot((ent, htn), original);
        }

        ent.Comp.ActiveRoot = null;
        ent.Comp.OriginalRoot = null;
        ent.Comp.KeptRoot = false;
        RemoveTraits(ent);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _plans.Clear();

        if (args.WasModified<MobFamilyPrototype>())
            Reroot();
    }

    /// <summary>Moves live mobs onto their family's root after the family was changed, such as by an upload.</summary>
    private void Reroot()
    {
        var query = EntityQueryEnumerator<NumobComponent, HTNComponent>();
        while (query.MoveNext(out var uid, out var numob, out var htn))
        {
            // A dead mob takes its root as it rises.
            if (numob.ActiveRoot is not { } active || !numob.TraitsApplied || !numob.Live || numob.KeptRoot)
                continue;

            var root = ResolveRoot(numob);
            if (root == active)
                continue;

            numob.ActiveRoot = root;
            SetRoot((uid, htn), root);
        }
    }

    /// <summary>The root the mob should run: its own, else its family's, else the default.</summary>
    private ProtoId<HTNCompoundPrototype> ResolveRoot(NumobComponent numob)
    {
        return numob.Root
            ?? (_proto.TryIndex(numob.ActiveFamily, out var family) ? family.Root : null)
            ?? DefaultRoot;
    }

    /// <summary>The family the mob's Numob names, else the highest-priority one that matches it.</summary>
    private MobFamilyPrototype? FindFamily(Entity<NumobComponent> ent)
    {
        return ent.Comp.Family != null && _proto.TryIndex(ent.Comp.Family, out var family)
            ? family
            : _family.Find(ent);
    }

    private void OnMapInit(Entity<NumobComponent> ent, ref MapInitEvent args)
    {
        if (ShouldRun(ent))
            Activate(ent);
    }

    /// <summary>Whether numob takes the mob now: with the cvar on, or always for a family that needs it.</summary>
    private bool ShouldRun(Entity<NumobComponent> ent)
    {
        return Enabled || FindFamily(ent)?.Always == true;
    }

    private void OnMobStateChanged(Entity<NumobComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
        {
            // A nested change, such as zombifying on death, can make the mob alive again before this handler runs.
            if (!_mobState.IsDead(ent))
                return;

            SetLive(ent, false);
            StandDown(ent);
            _patrol.Died(ent);
        }
        // Numob took the mob as it spawned, so it runs it again on rising whatever the cvar says now.
        // One whose factions changed while it lay dead rises into its new family.
        else if (args.OldMobState == MobState.Dead && ent.Comp.ActiveRoot != null)
            Reresolve(ent);
    }

    /// <summary>
    /// A dead mob keeps its traits, and with them its squad, memory and morale, so it rises as it fell. Its fight is
    /// dropped: the modules answer <see cref="MobStandDownEvent"/>. The NPC sleeps while dead, so it senses nothing.
    /// </summary>
    private void StandDown(Entity<NumobComponent> ent)
    {
        if (!ent.Comp.TraitsApplied)
            return;

        var ev = new MobStandDownEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    /// <summary>A zombie drops a family or traits named on its Numob for the family its new faction matches.</summary>
    private void OnZombified(Entity<NumobComponent> ent, ref EntityZombifiedEvent args)
    {
        Reresolve(ent, true);
    }

    /// <summary>
    /// Picks the mob's family again after its factions changed. A mob numob runs swaps to the new family's traits and
    /// root; one it doesn't run is taken if numob would take it as it spawned. With <paramref name="unpin"/>, a
    /// family and traits named on its Numob give way to the matching family, as for a zombie.
    /// </summary>
    public void Reresolve(Entity<NumobComponent> ent, bool unpin = false)
    {
        if (unpin && _family.Find(ent)?.ID != ent.Comp.ActiveFamily?.Id)
        {
            ent.Comp.Family = null;
            ent.Comp.Traits.Clear();
        }

        if (ent.Comp.ActiveRoot == null)
        {
            if (ShouldRun(ent))
                Activate(ent);

            return;
        }

        // A dead mob drops its old family's traits now and takes the new family's as it rises.
        if (ent.Comp.TraitsApplied && FindFamily(ent)?.ID != ent.Comp.ActiveFamily?.Id)
            RemoveTraits(ent);

        // Puts the root back too, which zombifying swaps for its own.
        Activate(ent);
    }

    /// <summary>The root task the mob's own prototype gives its HTN, or null.</summary>
    private string? PrototypeRoot(EntityUid uid)
    {
        return MetaData(uid).EntityPrototype is { } prototype
               && prototype.TryComp<HTNComponent>(out var original, _factory)
            ? original.RootTask.Task
            : null;
    }

    private void SetLive(Entity<NumobComponent> ent, bool live)
    {
        if (ent.Comp.Live == live)
            return;

        ent.Comp.Live = live;
        Count += live ? 1 : -1;
    }

    /// <summary>Removes components the traits added, except inventory, and restores the ones they replaced.</summary>
    private void RemoveTraits(Entity<NumobComponent> ent)
    {
        if (!ent.Comp.TraitsApplied)
            return;

        // Shut operators down while their dependencies still exist, even if the new family uses this root.
        _jobs.DropPlan(ent);
        var removed = new MobTraitsRemovedEvent();
        RaiseLocalEvent(ent, ref removed);

        // Works from what was recorded when the traits went on, which a prototype reload since can't change.
        foreach (var name in ent.Comp.AddedComponents)
        {
            if (name != _inventoryName && _factory.TryGetRegistration(name, out var registration))
                RemComp(ent, registration.Type);
        }

        // A mob that changes family must not keep its old family's values on its own components.
        if (MetaData(ent).EntityPrototype is { } prototype && ent.Comp.ReplacedComponents.Count > 0)
        {
            var original = new ComponentRegistry();
            foreach (var name in ent.Comp.ReplacedComponents)
            {
                if (prototype.Components.TryGetValue(name, out var entry))
                    original[name] = entry;
            }

            EntityManager.AddComponents(ent, original);
        }

        if (TryComp<HTNComponent>(ent, out var htn))
        {
            SetPlanEarlyExit(htn, false);
            RestoreVision(ent, htn);
            RestoreDoorUse(ent, htn);
        }

        ent.Comp.AddedComponents.Clear();
        ent.Comp.ReplacedComponents.Clear();
        ent.Comp.ActiveFamily = null;
        ent.Comp.ActiveTraits.Clear();
        ent.Comp.TraitsApplied = false;
    }

    /// <summary>
    /// Applies traits, sets the leash home and switches the mob's HTN root and vision to numob's, then raises
    /// <see cref="MobActivatedEvent"/>.
    /// </summary>
    private void Activate(Entity<NumobComponent> ent)
    {
        if (_mobState.IsDead(ent))
            return;

        if (!ent.Comp.TraitsApplied)
            ApplyTraits(ent);

        if (TryComp<MobLeashComponent>(ent, out var leash))
            TrySetHome(ent, leash);

        // Traits go on without an HTN, but only a mob with one runs numob.
        if (!TryComp<HTNComponent>(ent, out var htn))
            return;

        SetPlanEarlyExit(htn, _planEarlyExit);
        htn.Blackboard.SetValue(PathfindingSystem.WgAvoidHazardsKey, true);
        htn.Blackboard.SetValue(PathfindingSystem.WgSealedDoorsKey, true);
        htn.Blackboard.SetValue(NumobBlackboard.MeleeSwingRange,
            htn.Blackboard.GetValueOrDefault<float>(NumobBlackboard.MeleeRange, EntityManager) + MeleeSwingMargin);

        var activated = new MobActivatedEvent(ent.Comp.ActiveRoot == null);
        RaiseLocalEvent(ent, ref activated);

        SyncVision(ent, htn);

        if (ent.Comp.ActiveRoot == null)
        {
            ent.Comp.OriginalRoot = htn.RootTask.Task;
            if (ent.Comp.OriginalRoot == ResolveRoot(ent.Comp).Id && PrototypeRoot(ent) is { } original)
                ent.Comp.OriginalRoot = original;
        }

        // A family that keeps its members' own root task adds the traits on top of it.
        if (_proto.TryIndex(ent.Comp.ActiveFamily, out var kept) && kept.KeepRoot)
        {
            ent.Comp.KeptRoot = true;
            ent.Comp.ActiveRoot = htn.RootTask.Task;
        }
        else
        {
            var root = ResolveRoot(ent.Comp);
            ent.Comp.ActiveRoot = root;
            if (htn.RootTask.Task != root)
                SetRoot((ent, htn), root);
        }

        SetLive(ent, true);
    }

    /// <summary>Swaps the HTN root task, dropping any current plan.</summary>
    private void SetRoot(Entity<HTNComponent> ent, string root)
    {
        var wasEnabled = ent.Comp.Enabled;
        if (ent.Comp.Plan != null || ent.Comp.Planning)
            _htn.SetHTNEnabled(ent, false);

        ent.Comp.RootTask = new HTNCompoundTask { Task = root };
        _htn.SetHTNEnabled(ent, wasEnabled);
    }

    /// <summary>Picks the mob's family, adds or overrides its trait components and applies difficulty.</summary>
    private void ApplyTraits(Entity<NumobComponent> ent)
    {
        ent.Comp.TraitsApplied = true;

        var family = FindFamily(ent);
        ent.Comp.ActiveFamily = family?.ID;

        var prototype = MetaData(ent).EntityPrototype;
        var plan = GetPlan(family, CollectTraits(ent), prototype);
        ent.Comp.ActiveTraits.Clear();
        ent.Comp.ActiveTraits.AddRange(plan.Traits);

        // Only components the mob lacks now are added, and only those are removed again with the traits.
        ent.Comp.AddedComponents.Clear();
        foreach (var name in plan.Add.Keys)
        {
            if (!HasComp(ent, _factory.GetRegistration(name).Type))
                ent.Comp.AddedComponents.Add(name);
        }

        ent.Comp.ReplacedComponents.Clear();
        ent.Comp.ReplacedComponents.AddRange(plan.Replace.Keys);

        EntityManager.AddComponents(ent, plan.Add, false);
        EntityManager.AddComponents(ent, plan.Replace);
        ResetScaled(ent, plan, prototype);
        ApplyDifficulty(ent);

        if (TryComp<HTNComponent>(ent, out var htn))
            SyncDoorUse(ent, htn);

        var applied = new MobTraitsAppliedEvent();
        RaiseLocalEvent(ent, ref applied);
    }

    /// <summary>
    /// Plans the mob's traits again, for a module whose <see cref="MobCollectTraitsEvent"/> answer changed, such as a
    /// crewman given a new skill, and raises <see cref="MobTraitsAppliedEvent"/> again. New traits that keep the same
    /// components, such as a tuning swapped for another, put their values on the components in place, which keep what
    /// they hold, such as known hostiles; any other change takes the old traits off and puts the new on. Difficulty is
    /// scaled afresh either way. A mob numob doesn't run yet plans its traits as it activates.
    /// </summary>
    public void ReapplyTraits(EntityUid uid)
    {
        if (!TryComp<NumobComponent>(uid, out var numob) || !numob.TraitsApplied)
            return;

        Entity<NumobComponent> ent = (uid, numob);
        var family = FindFamily(ent);
        if (family?.ID != numob.ActiveFamily?.Id)
        {
            Reresolve(ent);
            return;
        }

        var prototype = MetaData(uid).EntityPrototype;
        var plan = GetPlan(family, CollectTraits(ent), prototype);
        if (SameTraits(plan.Traits, numob.ActiveTraits))
        {
            var applied = new MobTraitsAppliedEvent();
            RaiseLocalEvent(uid, ref applied);
            return;
        }

        if (TryRetune(ent, plan, prototype))
            return;

        RemoveTraits(ent);
        ApplyTraits(ent);
        if (TryComp<HTNComponent>(ent, out var htn))
            SyncVision(ent, htn);
        if (TryComp<MobLeashComponent>(ent, out var leash))
            TrySetHome(ent, leash);
    }

    /// <summary>
    /// Puts a plan's values on the trait components already on the mob, when it adds and replaces the same components as
    /// the traits on it, then scales difficulty afresh. False, changing nothing, when it doesn't.
    /// </summary>
    private bool TryRetune(Entity<NumobComponent> ent, TraitPlan plan, EntityPrototype? prototype)
    {
        var added = ent.Comp.AddedComponents;
        var replaced = ent.Comp.ReplacedComponents;
        if (replaced.Count != plan.Replace.Count)
            return false;

        foreach (var name in replaced)
        {
            if (!plan.Replace.ContainsKey(name))
                return false;
        }

        foreach (var name in added)
        {
            if (!plan.Add.ContainsKey(name))
                return false;
        }

        // A component the plan adds that the mob lacks needs the full apply.
        foreach (var name in plan.Add.Keys)
        {
            if (!added.Contains(name) && !HasComp(ent, _factory.GetRegistration(name).Type))
                return false;
        }

        // Slot ownership can change even when both sets use exactly the same components.
        foreach (var old in ent.Comp.ActiveTraits)
        {
            if (!plan.Traits.Contains(old) && _proto.TryIndex(old, out var trait) && trait.Slots.Count > 0)
            {
                _jobs.DropPlan(ent);
                break;
            }
        }

        // As when the traits went on, a component the mob had from elsewhere keeps its values, and so does its
        // inventory, which the traits never take off again.
        foreach (var name in added)
        {
            if (name != _inventoryName)
                CopyOnto(ent, name, plan.Add[name]);
        }

        foreach (var (name, entry) in plan.Replace)
        {
            CopyOnto(ent, name, entry);
        }

        ent.Comp.ActiveTraits.Clear();
        ent.Comp.ActiveTraits.AddRange(plan.Traits);
        ResetScaled(ent, plan, prototype);
        ApplyDifficulty(ent);

        if (TryComp<HTNComponent>(ent, out var htn))
        {
            SetPlanEarlyExit(htn, _planEarlyExit);
            SyncVision(ent, htn);
            SyncDoorUse(ent, htn);
        }

        var applied = new MobTraitsAppliedEvent();
        RaiseLocalEvent(ent, ref applied);
        return true;
    }

    /// <summary>
    /// Sets the HTN vision ranges to the mob's <see cref="MobSensesComponent.VisionRange"/>, keeping the blackboard's own
    /// the first time, or puts its own back when the range is gone.
    /// </summary>
    private void SyncVision(Entity<NumobComponent> ent, HTNComponent htn)
    {
        if (!TryComp<MobSensesComponent>(ent, out var senses) || senses.VisionRange <= 0f)
        {
            RestoreVision(ent, htn);
            return;
        }

        if (!ent.Comp.VisionSet)
        {
            ent.Comp.VisionSet = true;
            ent.Comp.OriginalVision = htn.Blackboard.ContainsKey(VisionKey) ? htn.Blackboard.GetValue<float>(VisionKey) : null;
            ent.Comp.OriginalAggroVision = htn.Blackboard.ContainsKey(AggroVisionKey)
                ? htn.Blackboard.GetValue<float>(AggroVisionKey)
                : null;
        }

        htn.Blackboard.SetValue(VisionKey, senses.VisionRange);
        htn.Blackboard.SetValue(AggroVisionKey, senses.VisionRange);
    }

    /// <summary>Puts back the vision ranges numob replaced.</summary>
    private static void RestoreVision(Entity<NumobComponent> ent, HTNComponent htn)
    {
        if (!ent.Comp.VisionSet)
            return;

        ent.Comp.VisionSet = false;
        RestoreValue(htn, VisionKey, ent.Comp.OriginalVision);
        RestoreValue(htn, AggroVisionKey, ent.Comp.OriginalAggroVision);
    }

    /// <summary>Lets the pathfinder open doors while the mob has <see cref="MobDoorUseComponent"/>, else puts back its own.</summary>
    private void SyncDoorUse(Entity<NumobComponent> ent, HTNComponent htn)
    {
        if (!HasComp<MobDoorUseComponent>(ent))
        {
            RestoreDoorUse(ent, htn);
            return;
        }

        if (!ent.Comp.NavInteractSet)
        {
            ent.Comp.NavInteractSet = true;
            ent.Comp.OriginalNavInteract = htn.Blackboard.ContainsKey(NPCBlackboard.NavInteract)
                ? htn.Blackboard.GetValue<bool>(NPCBlackboard.NavInteract)
                : null;
        }

        htn.Blackboard.SetValue(NPCBlackboard.NavInteract, true);
    }

    private const string NavAccessKey = "NavAccess";

    /// <summary>
    /// Lets a door-using mob path through access doors while it stands on its own grid, whose doors it opens
    /// (<see cref="MobDoorSystem.IsHomeDoor"/>). Away from it the mob uses its own access or the pry need.
    /// </summary>
    private void SyncHomeAccess(EntityUid uid, NumobComponent numob, HTNComponent htn)
    {
        var home = numob.NavInteractSet
            && _doors.MemberGrid(uid) is { } grid
            && Transform(uid).GridUid == grid;
        if (home == numob.HomeAccessSet)
            return;

        if (home)
        {
            // A mob granted access by its own system, as crew are, keeps that grant.
            if (htn.Blackboard.TryGetValue<bool>(NavAccessKey, out var own, EntityManager) && own)
                return;

            htn.Blackboard.SetValue(NavAccessKey, true);
        }
        else
        {
            htn.Blackboard.Remove<bool>(NavAccessKey);
        }

        numob.HomeAccessSet = home;
    }

    /// <summary>Puts back the NavInteract numob replaced: the prototype's own, or none.</summary>
    private static void RestoreDoorUse(Entity<NumobComponent> ent, HTNComponent htn)
    {
        if (!ent.Comp.NavInteractSet)
            return;

        if (ent.Comp.HomeAccessSet)
        {
            ent.Comp.HomeAccessSet = false;
            htn.Blackboard.Remove<bool>(NavAccessKey);
        }

        ent.Comp.NavInteractSet = false;
        if (ent.Comp.OriginalNavInteract is { } original)
            htn.Blackboard.SetValue(NPCBlackboard.NavInteract, original);
        else
            htn.Blackboard.Remove<bool>(NPCBlackboard.NavInteract);
    }

    private static void RestoreValue(HTNComponent htn, string key, float? original)
    {
        if (original is { } value)
            htn.Blackboard.SetValue(key, value);
        else
            htn.Blackboard.Remove<float>(key);
    }

    /// <summary>Copies a registry entry's data fields onto the mob's component of that name, keeping its runtime state.</summary>
    private void CopyOnto(EntityUid uid, string name, EntityPrototype.ComponentRegistryEntry entry)
    {
        if (!TryComp(uid, _factory.GetRegistration(name).Type, out var existing))
            return;

        object? target = existing;
        _serialization.CopyTo(entry.Component, ref target, notNullableOverride: true);
    }

    private static bool SameTraits(List<ProtoId<MobTraitPrototype>> a, List<ProtoId<MobTraitPrototype>> b)
    {
        if (a.Count != b.Count)
            return false;

        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
                return false;
        }

        return true;
    }

    /// <summary>
    /// The mob's own traits: those modules add for it (<see cref="MobCollectTraitsEvent"/>), then those named on its
    /// Numob. Scratch, valid until the next call.
    /// </summary>
    private List<ProtoId<MobTraitPrototype>> CollectTraits(Entity<NumobComponent> ent)
    {
        _collected.Clear();
        var ev = new MobCollectTraitsEvent(_collected);
        RaiseLocalEvent(ent, ref ev);
        _collected.AddRange(ent.Comp.Traits);
        return _collected;
    }

    /// <summary>Puts one more trait on a live mob without touching the components it already has.</summary>
    public bool AddTrait(Entity<NumobComponent?> ent, ProtoId<MobTraitPrototype> id)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || !ent.Comp.TraitsApplied
            || ent.Comp.ActiveTraits.Contains(id)
            || !_proto.TryIndex(id, out var trait))
            return false;

        foreach (var included in trait.Includes)
        {
            AddTrait(ent, included);
        }

        foreach (var name in trait.Components.Keys)
        {
            if (!HasComp(ent, _factory.GetRegistration(name).Type))
                ent.Comp.AddedComponents.Add(name);
        }

        EntityManager.AddComponents(ent, trait.Components, false);
        ent.Comp.Traits.Add(id);
        ent.Comp.ActiveTraits.Add(id);
        return true;
    }

    /// <summary>Merges the family's and the mob's traits into components to add and replace, cached.</summary>
    private TraitPlan GetPlan(MobFamilyPrototype? family, List<ProtoId<MobTraitPrototype>> own,
        EntityPrototype? prototype)
    {
        var key = $"{family?.ID}|{string.Join(',', own)}|{prototype?.ID}";
        if (_plans.TryGetValue(key, out var plan))
            return plan;

        plan = new TraitPlan();

        MobTraitPrototype? body = null;
        MobTraitPrototype? doctrine = null;
        var abilities = new List<MobTraitPrototype>();
        var tunings = new List<MobTraitPrototype>();

        void Sort(List<ProtoId<MobTraitPrototype>> ids)
        {
            foreach (var id in ids)
            {
                if (!_proto.TryIndex(id, out var trait))
                    continue;

                switch (trait.Layer)
                {
                    case MobTraitLayer.Body:
                        body = trait;
                        break;
                    case MobTraitLayer.Doctrine:
                        doctrine = trait;
                        break;
                    case MobTraitLayer.Ability:
                        if (!abilities.Contains(trait))
                            abilities.Add(trait);
                        break;
                    case MobTraitLayer.Tuning:
                        tunings.Remove(trait);
                        tunings.Add(trait);
                        break;
                }
            }
        }

        if (family != null)
            Sort(family.Traits);

        Sort(own);

        var merged = new Dictionary<string, MappingDataNode>();
        var existingData = prototype == null ? null : _proto.GetPrototypeData(prototype);

        var seen = new HashSet<string>();

        void Merge(MobTraitPrototype trait)
        {
            if (!seen.Add(trait.ID))
                return;

            // Included traits go first, so the trait that includes them overrides their values.
            foreach (var id in trait.Includes)
            {
                if (family != null && family.Without.Contains(id))
                    continue;

                if (_proto.TryIndex(id, out var included))
                    Merge(included);
            }

            var tuning = trait.Layer == MobTraitLayer.Tuning;
            plan.Traits.Add(trait.ID);
            foreach (var (name, mapping) in TraitData(trait))
            {
                if (merged.TryGetValue(name, out var below))
                    merged[name] = Compose(name, below, mapping);
                else if (!tuning || existingData != null && existingData.ContainsKey(name))
                    merged[name] = mapping;
            }
        }

        // Layers merge in order body, doctrine, abilities, tunings. A tuning only touches components the mob
        // already has or an earlier layer adds.
        if (body != null)
            Merge(body);

        if (doctrine != null)
            Merge(doctrine);

        foreach (var trait in abilities)
        {
            Merge(trait);
        }

        foreach (var trait in tunings)
        {
            Merge(trait);
        }

        foreach (var (name, mapping) in merged)
        {
            if (existingData == null || !existingData.TryGetValue(name, out var existing))
            {
                plan.Add[name] = Build(name, mapping);
                continue;
            }

            var composed = Compose(name, mapping, existing);
            if (composed.Count > existing.Count)
                plan.Replace[name] = Build(name, composed);
        }

        _plans[key] = plan;
        return plan;
    }

    /// <summary>The YAML of each component a trait lists, by component name.</summary>
    private Dictionary<string, MappingDataNode> TraitData(MobTraitPrototype trait)
    {
        var data = new Dictionary<string, MappingDataNode>();
        if (!_proto.TryGetMapping(typeof(MobTraitPrototype), trait.ID, out var mapping)
            || !mapping.TryGet<SequenceDataNode>("components", out var components))
            return data;

        foreach (var component in components)
        {
            if (component is not MappingDataNode node || !node.TryGet<ValueDataNode>("type", out var type))
                continue;

            var copy = node.Copy();
            copy.Remove("type");
            data[type.Value] = copy;
        }

        return data;
    }

    private MappingDataNode Compose(string name, MappingDataNode below, MappingDataNode above)
    {
        return (MappingDataNode) _serialization.PushComposition(_factory.GetRegistration(name).Type, below, above);
    }

    private EntityPrototype.ComponentRegistryEntry Build(string name, MappingDataNode mapping)
    {
        var component = (IComponent) _serialization.Read(_factory.GetRegistration(name).Type, mapping,
            notNullableOverride: true)!;
        return new EntityPrototype.ComponentRegistryEntry(component);
    }

    /// <summary>
    /// Lets a mob that breaks obstacles on its path do so only while <paramref name="smash"/> is set.
    /// </summary>
    private void UpdateSmashing(MobSensesComponent senses, HTNComponent htn, bool smash)
    {
        if (senses.OwnSmash == null)
        {
            senses.OwnSmash = htn.Blackboard.TryGetValue<bool>(NPCBlackboard.NavSmash, out var own, EntityManager)
                && own;
            senses.Smashing = senses.OwnSmash.Value;
        }

        if (!senses.OwnSmash.Value || senses.Smashing == smash)
            return;

        senses.Smashing = smash;
        htn.Blackboard.SetValue(NPCBlackboard.NavSmash, smash);
    }

    /// <summary>
    /// Fails the walk of a mob that has not moved for its stuck time, and sends its next paths round obstacles.
    /// </summary>
    private void CheckStuck(EntityUid uid, MobSensesComponent senses, TimeSpan now)
    {
        var position = _transform.GetWorldPosition(uid);
        if (!TryComp<NPCSteeringComponent>(uid, out var steering)
            || steering.Status != SteeringStatus.Moving
            // The first look at a new mob has no earlier position to compare with.
            || senses.StuckSince == TimeSpan.Zero
            || (position - senses.StuckPosition).Length() > senses.StuckDistance
            // What it walked to was deleted, so there is nowhere left to be stuck on the way to.
            || !steering.Coordinates.IsValid(EntityManager)
            // A mob standing beside what it walks to, such as its melee target, is where it wants to be.
            || (_transform.ToMapCoordinates(steering.Coordinates).Position - position).Length() <= senses.StuckNear
            // A mob breaking through an obstacle stands still while its swings land, and between them.
            || senses.Smashing
            && (_meleeWeapon.TryGetWeapon(uid, out _, out var weapon) && weapon.NextAttack > now
                || BreaksThrough(uid, senses, steering, position, now)))
        {
            senses.StuckPosition = position;
            senses.StuckSince = now;
            return;
        }

        if ((now - senses.StuckSince).TotalSeconds < senses.StuckTime)
            return;

        senses.StuckSince = now;
        // Within a tile of a point a mate stands on, the mob is as near as it gets: it has arrived.
        if (GoalHeldByMob(uid, steering, position))
        {
            steering.Status = SteeringStatus.InRange;
            return;
        }

        senses.DetourUntil = now + TimeSpan.FromSeconds(senses.StuckDetour);
        steering.Status = SteeringStatus.NoPath;
        Log(uid, MobDecisionKind.NoPath, _transform.GetMapCoordinates(uid));
    }

    /// <summary>
    /// Whether the mob's next path node is an obstacle it can break, within its reach. Traced once a stuck time while
    /// it breaks it.
    /// </summary>
    private bool BreaksThrough(EntityUid uid, MobSensesComponent senses, NPCSteeringComponent steering,
        Vector2 position, TimeSpan now)
    {
        if (!steering.CurrentPath.TryPeek(out var node)
            || node.Data.Damage <= 0f
            || (_transform.ToMapCoordinates(node.Coordinates).Position - position).Length() > BreakReach)
            return false;

        if (_trace && now >= senses.NextBreakTrace && TryComp<MapGridComponent>(node.GraphUid, out var grid))
        {
            senses.NextBreakTrace = now + TimeSpan.FromSeconds(senses.StuckTime);
            foreach (var obstacle in _map.GetLocalAnchoredEntities(node.GraphUid, grid, node.Box))
            {
                if (!HasComp<DestructibleComponent>(obstacle))
                    continue;

                TraceNote(uid, "smash", $"breaks through {MetaData(obstacle).EntityPrototype?.ID ?? "?"} "
                    + $"{GetNetEntity(obstacle).Id}, its damage {node.Data.Damage:0}");
                break;
            }
        }

        return true;
    }

    /// <summary>How near the next path node a smashing mob stands to be swinging at it.</summary>
    private const float BreakReach = 1.5f;

    /// <summary>Whether the mob is within a tile of its walk's end and another mob, living or not, lies on that end.</summary>
    private bool GoalHeldByMob(EntityUid uid, NPCSteeringComponent steering, Vector2 position)
    {
        var goal = _transform.ToMapCoordinates(steering.Coordinates);
        if ((goal.Position - position).Length() > steering.Range + 1f)
            return false;

        _goalHolders.Clear();
        _lookup.GetEntitiesInRange(goal, 0.5f, _goalHolders);
        foreach (var other in _goalHolders)
        {
            if (other.Owner != uid)
                return true;
        }

        return false;
    }

    private readonly HashSet<Entity<MobStateComponent>> _goalHolders = new();

    /// <summary>
    /// Removes traits from dead mobs, fails stuck walks, sets how often each mob plans and replans on sense changes.
    /// </summary>
    public override void Update(float frameTime)
    {
        if (!Running)
            return;

        var now = _timing.CurTime;
        if (_trace)
            PollTrace(now);

        var rethinks = 0;
        var awake = 0;
        // Awake mobs are few and numobs many, so the per-tick query starts from ActiveNPC.
        var query = EntityQueryEnumerator<ActiveNPCComponent, NumobComponent, HTNComponent>();
        while (query.MoveNext(out var uid, out _, out var ai, out var htn))
        {
            awake++;
            // A short planning job can finish between two low-energy thinks.
            if (htn.PlanningJob != null && htn.PlanningJob != ai.SeenJob && ai.FarPlanScale > 1f)
                StretchPlanning(uid, ai, htn, now);
            TallyPlans(ai, htn);
            if (!Thinks(uid, frameTime, out _))
                continue;

            if (IsRestrained(uid))
            {
                Protest(uid, ai, now);
                continue;
            }

            // What its paths may cross changes as it boards a ship or straps on a pack. A mob that thinks every tick
            // looks every third; one in low energy, which seldom thinks, each time.
            _sensesQuery.TryComp(uid, out var senses);
            if (senses is { LowEnergy: true } || WGTickSpread.Due(uid, _timing.CurTick, PathRuleTicks))
            {
                SyncHomeAccess(uid, ai, htn);
                SyncSpaceWalk(uid, htn);
            }

            TraceWalk(uid);
            if (senses != null)
            {
                if (senses.StuckTime > 0f && now >= senses.NextStuckCheck)
                {
                    senses.NextStuckCheck = now + TimeSpan.FromSeconds(senses.StuckTime / StuckChecks);
                    CheckStuck(uid, senses, now);
                }

                var calm = senses.Hostile == null && now >= senses.AlertUntil;
                if (senses.OwnPlanInterval <= 0f)
                    senses.OwnPlanInterval = htn.PlanCooldown;
                // The plan step is paced by Thinks, but each step gets the time since the last, so the replan wait
                // is stretched as well or low energy would plan as often as ever.
                htn.PlanCooldown = Pace(uid, calm && senses.CalmPlanInterval > 0f
                    ? senses.CalmPlanInterval
                    : senses.OwnPlanInterval);
                UpdateSmashing(senses, htn, (senses.CalmSmash || !calm) && now >= senses.DetourUntil);

                // A fight has started: the walk to a downed foe ends, as its treatment does.
                if (!calm && htn.Plan != null && _aid.DropFoe(uid))
                {
                    senses.Rethink = true;
                    senses.DropPlan = true;
                }
            }

            if (senses?.Rethink ?? ai.Rethink)
            {
                // The replan plans on fresh senses: it waits for the staggered pass MobSensesSystem.Rethink brought
                // forward, unless the mob senses no passes or the pass is overdue.
                var fresh = senses == null || RethinkReady(senses, now) || !ai.Live;
                if (fresh && rethinks < MaxRethinks)
                {
                    rethinks++;
                    ai.Rethink = false;
                    if (senses != null)
                    {
                        // A new plan only replaces a running one that ranks lower, so a plan that must stop is
                        // ended here.
                        if (senses.DropPlan && htn.Plan != null)
                        {
                            _htn.ShutdownTask(htn.Plan.CurrentOperator, htn.Blackboard, HTNOperatorStatus.Failed);
                            _htn.ShutdownPlan(htn);
                        }

                        senses.DropPlan = false;
                        MobSensesSystem.MarkPlanned(senses);
                    }

                    _htn.Replan(htn);
                }
            }
            else if (senses != null
                && htn.Plan == null
                && htn.PlanningJob == null
                && (senses.Hostile != null || now < senses.AlertUntil))
            {
                // A mob with no plan waits at most its own plan interval, or the idle one with a hostile or alert.
                var wait = senses.IdlePlanInterval;
                if (wait > 0f)
                    htn.PlanAccumulator = MathF.Min(htn.PlanAccumulator, wait);
            }
        }

        FlushStats(now, awake);
    }

    /// <summary>Whether a replan asked for may run: the sense pass it waits for is in, or overdue.</summary>
    private static bool RethinkReady(MobSensesComponent senses, TimeSpan now)
    {
        return senses.LastSense >= senses.RethinkAt || now - senses.RethinkAt >= RethinkWait;
    }

    /// <summary>
    /// Once per plan, pushes the next replan of a mob far from every player and out of contact back by
    /// <see cref="NumobComponent.FarPlanScale"/> of its plan cooldown.
    /// </summary>
    private void StretchPlanning(EntityUid uid, NumobComponent ai, HTNComponent htn, TimeSpan now)
    {
        var far = _sensesQuery.TryComp(uid, out var senses)
            ? senses.Far && !MobSensesSystem.InContact(senses, now)
            : IsFarFromPlayers(ai, _transform.GetMapCoordinates(uid));
        if (far)
            htn.PlanAccumulator = MathF.Max(htn.PlanAccumulator, htn.PlanCooldown * ai.FarPlanScale);
    }

    /// <summary>
    /// Whether the point lies beyond the mob's <see cref="NumobComponent.FarRange"/> of every living player on its map,
    /// by the NPC sleep pass's snapshot, including maps with no players.
    /// </summary>
    public bool IsFarFromPlayers(NumobComponent ai, MapCoordinates point)
    {
        return IsFarFromPlayers(point, ai.FarRange);
    }

    /// <summary>
    /// Whether the point lies beyond the range of every living player on its map, by the NPC sleep pass's snapshot.
    /// A disabled or incomplete sleep survey does not throttle perception.
    /// </summary>
    public bool IsFarFromPlayers(MapCoordinates point, float range)
    {
        return _npc.WgFarFromPlayers(point, range);
    }

    /// <summary>The names of the components a family's traits put on every member.</summary>
    public HashSet<string> TraitComponents(MobFamilyPrototype family)
    {
        var plan = GetPlan(family, new List<ProtoId<MobTraitPrototype>>(), null);
        var names = new HashSet<string>(plan.Add.Keys);
        names.UnionWith(plan.Replace.Keys);
        return names;
    }

    /// <summary>The merged traits and the components they add to or replace on a mob.</summary>
    private sealed class TraitPlan
    {
        public readonly List<ProtoId<MobTraitPrototype>> Traits = new();
        public readonly ComponentRegistry Add = new();
        public readonly ComponentRegistry Replace = new();
    }

    private static readonly string[] DecisionNames = Enum.GetNames<MobDecisionKind>();

    /// <summary>Records one of numob's own decisions in the mob's log and counts it.</summary>
    public new void Log(EntityUid uid, MobDecisionKind kind, MapCoordinates? position = null, float score = 0f)
    {
        if (_trace && TryComp<NumobComponent>(uid, out var ai))
            TraceDecision((uid, ai), kind, position, score);
        Log(uid, DecisionNames[(int) kind], position, score);
    }

    /// <summary>
    /// Records a decision another module names in the mob's log and counts it, while
    /// <see cref="NumobCVars.NumobDecisionLog"/> is on.
    /// </summary>
    public new void Log(EntityUid uid, string kind, MapCoordinates? position = null, float score = 0f)
    {
        if (!_decisionLog || !TryComp<NumobComponent>(uid, out var ai))
            return;

        ai.Log[ai.LogNext] = new MobDecision(_timing.CurTime, kind, position?.Position ?? default, score);
        ai.LogNext = (ai.LogNext + 1) % ai.Log.Length;
        ai.Counts[kind] = ai.Counts.GetValueOrDefault(kind) + 1;
    }

    /// <summary>
    /// Whether the mob already faces the angle within its <see cref="MobSensesComponent.FaceTolerance"/>, so a turn
    /// to it can be left out.
    /// </summary>
    public bool Faces(EntityUid uid, Angle goal, TransformComponent xform)
    {
        return _sensesQuery.TryComp(uid, out var senses)
            && senses.FaceTolerance > 0f
            && Math.Abs(Angle.ShortestDistance(_transform.GetWorldRotation(xform), goal).Degrees)
            <= senses.FaceTolerance;
    }

    /// <summary>Turns the mob to the angle, unless it faces near enough to it already.</summary>
    public void Face(EntityUid uid, Angle goal, TransformComponent? xform = null)
    {
        if (Resolve(uid, ref xform) && !Faces(uid, goal, xform))
            _rotate.TryFaceAngle(uid, goal, xform);
    }

    /// <summary>Turns the mob to the point on its map, unless it faces near enough to it already.</summary>
    public void FaceTo(EntityUid uid, Vector2 point)
    {
        var xform = Transform(uid);
        var offset = point - _transform.GetWorldPosition(xform);
        if (offset.LengthSquared() > 0.01f)
            Face(uid, offset.ToWorldAngle(), xform);
    }

    /// <summary>Lets the mob's paths cross open space while it can move there, such as with a jetpack.</summary>
    private void SyncSpaceWalk(EntityUid uid, HTNComponent htn)
    {
        var can = CanMoveInSpace(uid);
        // The key is only ever set to true, so its presence is the setting.
        if (htn.Blackboard.ContainsKey(PathfindingSystem.WgSpaceKey) == can)
            return;

        if (can)
            htn.Blackboard.SetValue(PathfindingSystem.WgSpaceKey, true);
        else
            htn.Blackboard.Remove<bool>(PathfindingSystem.WgSpaceKey);
    }

    /// <summary>Whether the mob floats in open space: off any grid, or over no tile of the grid it is on.</summary>
    public bool IsAdrift(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid)
            return true;

        return TryComp<MapGridComponent>(grid, out var gridComp)
            && (!_map.TryGetTileRef(grid, gridComp, xform.Coordinates, out var tile) || tile.Tile.IsEmpty);
    }

    /// <summary>The nearest cell of open space beside the grid within the range, to step off the hull into.</summary>
    public bool TryNearestOpenSpace(EntityUid uid, int range, out EntityCoordinates open)
    {
        open = default;
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        var origin = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        foreach (var tile in MobHazardSystem.TilesOutward(origin, range))
        {
            if (_map.TryGetTileRef(grid, gridComp, tile, out var tileRef) && !tileRef.Tile.IsEmpty
                || _map.GetAnchoredEntities(grid, gridComp, tile).MoveNext(out _))
                continue;

            open = _map.GridTileToLocal(grid, gridComp, tile);
            return true;
        }

        return false;
    }

    /// <summary>Whether the mob stands in vacuum on a grid: on the hull outside, or in a room open to space.</summary>
    public bool InVacuum(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        var tile = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        return _atmos.GetTileMixture(grid, xform.MapUid, tile) is not { } air
            || air.Pressure < Content.Shared.Atmos.Atmospherics.WarningLowPressure;
    }

    /// <summary>Whether the mob can fly, swims through space or uses a jetpack.</summary>
    public bool CanMoveInSpace(EntityUid uid)
    {
        // CanMoveInAir doesn't count: every species has it for z-levels, and it gives no hold on anything in open space.
        return HasComp<MovementAlwaysTouchingComponent>(uid)
            || HasComp<JetpackUserComponent>(uid)
            // The pack is off while the mob stands still, and goes on once it moves off a grid.
            || _gear.HasJetpack(uid);
    }

    /// <summary>Whether the mob can move at all. A plant with no speed cannot.</summary>
    public bool CanWalk(EntityUid uid)
    {
        return !TryComp<MovementSpeedModifierComponent>(uid, out var speed) || speed.CurrentSprintSpeed > 0f;
    }

    /// <summary>The point relative to the grid under it, or to its map off a grid, as the pathfinder needs.</summary>
    public EntityCoordinates ToGridCoordinates(MapCoordinates point)
    {
        // A point kept across a path request can be on a map that is gone, such as an FTL map a grid just left.
        if (!_map.MapExists(point.MapId))
            return EntityCoordinates.Invalid;

        return _map.TryFindGridAt(point, out var grid, out _)
            ? _transform.ToCoordinates(grid, point)
            : _transform.ToCoordinates(point);
    }

    /// <summary>Resolve an outside source once, excluding environmental, deleted and self damage.</summary>
    public bool TryAttacker(EntityUid victim, EntityUid? origin, out EntityUid attacker)
    {
        attacker = default;
        if (origin is not { } source || source == victim || TerminatingOrDeleted(source))
            return false;

        attacker = Attacker(source);
        return attacker != victim && !TerminatingOrDeleted(attacker);
    }

    /// <summary>The mob behind a damage origin: the holder of a gun or tool, else the origin itself.</summary>
    public EntityUid Attacker(EntityUid origin)
    {
        var uid = origin;
        for (var i = 0; i < MaxHolderDepth; i++)
        {
            if (HasComp<MobStateComponent>(uid))
                return uid;

            // A shooter deleted while its round was in flight has no transform left.
            if (!TryComp(uid, out TransformComponent? xform))
                break;

            var parent = xform.ParentUid;
            if (!parent.IsValid() || HasComp<MapGridComponent>(parent) || HasComp<MapComponent>(parent))
                break;

            uid = parent;
        }

        return HasComp<MobStateComponent>(uid) ? uid : origin;
    }

    /// <summary>
    /// Whether the target is on the mob's grid or one joined to it through docks, such as ship, station and the ship
    /// docked beyond it, or the mob can move in space.
    /// </summary>
    public bool CanReach(EntityUid uid, MapCoordinates target)
    {
        return CanMoveInSpace(uid) || CanWalkTo(uid, target);
    }

    /// <summary>Whether the target is on the mob's grid or one joined to it through docks.</summary>
    public bool CanWalkTo(EntityUid uid, MapCoordinates target)
    {
        if (Transform(uid).GridUid is not { } ownGrid || !_map.TryFindGridAt(target, out var targetGrid, out _))
            return false;

        return targetGrid == ownGrid || _navigation.TryNextGrid(ownGrid, targetGrid, out _);
    }

    /// <summary>Sets the leash home to where the mob stands, if it has none yet.</summary>
    private bool TrySetHome(EntityUid uid, MobLeashComponent leash)
    {
        if (leash.Home.IsValid(EntityManager))
            return true;

        var xform = Transform(uid);
        if ((xform.GridUid ?? xform.MapUid) is not { } parent)
            return false;

        leash.HomeGrid = xform.GridUid;
        leash.Home = _transform.ToCoordinates(parent, _transform.GetMapCoordinates(uid, xform));
        return true;
    }

    /// <summary>
    /// The circle round the place the mob fetches things from: its home area when it has one, else its home grid,
    /// else the grid it stands on. False off any grid, and for a grid or area with no size yet, such as a grid with no
    /// tiles: the lookup needs a positive radius.
    /// </summary>
    public bool TryGetHomeReach(EntityUid uid, out MapCoordinates centre, out float radius)
    {
        centre = MapCoordinates.Nullspace;
        radius = 0f;
        Box2 box;
        TryComp<MobLeashComponent>(uid, out var leash);
        var grid = leash?.HomeGrid ?? Transform(uid).GridUid;
        if (leash != null && _area.TryGetArea((uid, leash), out var area, out var areaGrid))
        {
            grid = areaGrid;
            box = area.Enlarged(leash.Stray);
        }
        else if (TryComp<MapGridComponent>(grid, out var gridComp))
        {
            box = gridComp.LocalAABB;
        }
        else
        {
            return false;
        }

        if (Transform(grid!.Value).MapID != Transform(uid).MapID)
            return false;

        centre = BoxCircle(grid.Value, box, out radius);
        return radius > 0f;
    }

    /// <summary>The circle round a box in the grid's local coordinates, on the map.</summary>
    private MapCoordinates BoxCircle(EntityUid grid, Box2 box, out float radius)
    {
        var xform = Transform(grid);
        radius = box.Size.Length() / 2f;
        return new MapCoordinates(Vector2.Transform(box.Center, _transform.GetWorldMatrix(xform)), xform.MapID);
    }

    /// <summary>Whether the grid is a ship small enough to be searched whole (<see cref="NumobCVars.NumobShipSearch"/>).</summary>
    public bool IsSearchedWhole(EntityUid? grid)
    {
        return grid is { } uid
               && HasComp<ShuttleComponent>(uid)
               && TryComp<MapGridComponent>(uid, out var gridComp)
               && MathF.Max(gridComp.LocalAABB.Width, gridComp.LocalAABB.Height) <= _shipSearch;
    }

    /// <summary>
    /// The circle round the whole ship the mob stands on, for a search that covers the ship and not only its own
    /// range. False off a ship, on one too big (<see cref="IsSearchedWhole"/>) or on one with no tiles. Keep only what
    /// is on <paramref name="grid"/>: the circle reaches past the hull.
    /// </summary>
    public bool TryGetShipReach(EntityUid uid, out EntityUid grid, out MapCoordinates centre, out float radius)
    {
        grid = default;
        centre = MapCoordinates.Nullspace;
        radius = 0f;
        if (Transform(uid).GridUid is not { } on || !IsSearchedWhole(on))
            return false;

        grid = on;
        centre = BoxCircle(on, Comp<MapGridComponent>(on).LocalAABB, out radius);
        return radius > 0f;
    }

    /// <summary>
    /// The circle a mob searches for <paramref name="range"/>: the whole ship it stands on when it is searched whole,
    /// else the range round the mob. <paramref name="grid"/> is the ship, to keep only what is on it.
    /// </summary>
    public MapCoordinates SearchCircle(EntityUid uid, float range, out float radius, out EntityUid? grid)
    {
        if (TryGetShipReach(uid, out var ship, out var centre, out radius))
        {
            grid = ship;
            return centre;
        }

        grid = null;
        radius = range;
        return _transform.GetMapCoordinates(uid);
    }

    /// <summary>
    /// Whether the position is in the place the mob fetches things from: on its home grid, and inside its home area
    /// when it has one. With no leash, on the grid it stands on.
    /// </summary>
    public bool IsInHome(EntityUid uid, EntityUid? grid, MapCoordinates position)
    {
        if (grid == null)
            return false;

        if (!TryComp<MobLeashComponent>(uid, out var leash) || leash.HomeGrid == null)
            return grid == Transform(uid).GridUid;

        if (grid != leash.HomeGrid)
            return false;

        return !_area.TryGetArea((uid, leash), out var box, out var areaGrid)
            || _area.IsInBox(areaGrid, box.Enlarged(leash.Stray), position);
    }

    /// <summary>Whether the position is within leash range of home, whatever is under it. True with no leash.</summary>
    public bool IsInLeashRange(EntityUid uid, MapCoordinates position)
    {
        if (!TryComp<MobLeashComponent>(uid, out var leash) || leash.Range <= 0f || !TrySetHome(uid, leash))
            return true;

        return NearHome(leash, position, leash.Range);
    }

    /// <summary>
    /// True if on the home grid and within leash range of home, or within Stray of the home area for a leash that
    /// uses one, or with no leash. Sets home first if unset. With <paramref name="search"/> the leash is longer by
    /// its search stray.
    /// </summary>
    public bool IsInsideLeash(EntityUid uid, EntityUid? grid, MapCoordinates position, bool search = false)
    {
        if (!TryComp<MobLeashComponent>(uid, out var leash) || leash.Range <= 0f)
            return true;

        if (!TrySetHome(uid, leash))
            return true;

        if (grid != leash.HomeGrid)
            return false;

        // A search aboard a ship covers the whole ship, and a patrol of the whole grid the whole grid.
        if (search && IsSearchedWhole(grid) || CompOrNull<MobPatrolComponent>(uid)?.WholeGrid == true)
            return true;

        var extra = search ? leash.SearchStray : 0f;
        if (leash.Area && _area.TryGetArea((uid, leash), out var box, out var areaGrid))
            return _area.IsInBox(areaGrid, box.Enlarged(leash.Stray + extra), position);

        return NearHome(leash, position, leash.Range + extra);
    }

    /// <summary>Whether the position is on the leash home's map and within <paramref name="range"/> of it.</summary>
    private bool NearHome(MobLeashComponent leash, MapCoordinates position, float range)
    {
        var home = _transform.ToMapCoordinates(leash.Home);
        return position.MapId == home.MapId && (position.Position - home.Position).Length() <= range;
    }

    /// <summary>Sets the leash home of a leashed mob to where it stands, if it has none yet.</summary>
    public void EnsureHome(EntityUid uid)
    {
        if (TryComp<MobLeashComponent>(uid, out var leash) && leash.Range > 0f)
            TrySetHome(uid, leash);
    }
}
