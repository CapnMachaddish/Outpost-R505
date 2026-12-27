using Content.Server._WG.Numob;
using System.Linq;
using Content.Server.Bed.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Morgue.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Onyx.Medical.Tourniquet;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.Wolfmed.Autodoc;
using Content.Shared._WG.Wolfmed.Consciousness;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// NPC medics (<see cref="WGCrewMedicComponent"/>). Once a second every free medic picks the patient most in need on
/// its home grid or a ship docked to it: the dead who can be brought back, then hearts in arrest, the unconscious, the
/// downed and bleeding, the downed, those who called for help, and those lying in a bed in Medical. A paramedic takes
/// anyone not yet in Medical; a surgeon works the beds. Each step reads the patient as they are, so another medic's or a
/// player's work is never repeated: restart the heart, tie off a limb's arterial bleed, dress what bleeds, give a
/// stimulant to the unconscious and antitoxin to the poisoned, then patch brute and burn. A paramedic does the
/// lifesaving where the patient lies and drags anyone downed or badly hurt to a free bed in Medical, or the
/// unrevivable dead to the morgue; minor injuries it patches on the spot. Treatments use the real healing items'
/// effects and the Wolfmed revival rules, each behind a do-after the medic must stand still for. A surgeon also runs
/// the autodoc (<c>WGCrewMedicSystem.Surgery.cs</c>), operates by hand when no pod is free
/// (<c>WGCrewMedicSystem.Table.cs</c>) and clones the consenting dead (<c>WGCrewMedicSystem.Cloning.cs</c>).
/// </summary>
public sealed partial class WGCrewMedicSystem : EntitySystem, IMobJob
{
    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGCrewMedicStage>();

    int IMobJob.Priority => 80;
    string IMobJob.JobName => "Medic";
    MobJobCategory IMobJob.Category => MobJobCategory.Emergency;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGCrewMedicComponent>(mob)?.Revision ?? 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = Reach;
        return Destination(mob, out goal);
    }

    /// <summary>No way to the patient or the bed: it gives the patient up for a while.</summary>
    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (TryComp<WGCrewMedicComponent>(mob, out var medic) && medic.Patient is { } patient)
            GiveUp((mob, medic), patient);
    }

    /// <summary>A failed move can also follow a plan without a path, for example to a wall.</summary>
    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        if (end == MobJobEnd.Failed)
            ((IMobJob) this).GoalUnreachable(mob, MobJobFailure.Blocked);
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        return stage switch
        {
            nameof(WGCrewMedicStage.Carry) => MobJobSystem.Until(PutDown(mob)),
            nameof(WGCrewMedicStage.Pod) => MobJobSystem.Until(AttendPod(mob)),
            nameof(WGCrewMedicStage.Table) => MobJobSystem.Until(Operate(mob)),
            nameof(WGCrewMedicStage.Hold) => MobJobSystem.Until(TakeHoldAgain(mob)),
            nameof(WGCrewMedicStage.TakeIn) => MobJobSystem.Until(TakeIn(mob)),
            nameof(WGCrewMedicStage.ToPod) => MobJobSystem.Until(TakeToPod(mob)),
            nameof(WGCrewMedicStage.ToTable) => MobJobSystem.Until(TakeToTable(mob)),
            nameof(WGCrewMedicStage.Treat) => MobJobSystem.Until(Tend(mob)),
            _ => HTNOperatorStatus.Finished,
        };
    }

    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private EntityStorageSystem _storage = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private HealingSystem _healing = default!;
    [Dependency] private Content.Server.Chemistry.EntitySystems.HypospraySystem _hypospray = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TourniquetSystem _tourniquet = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private WolfmedCallForHelpSystem _callForHelp = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;
    [Dependency] private WolfmedRevivalSystem _revival = default!;
    [Dependency] private WolfmedToxinSystem _toxin = default!;
    [Dependency] private WoundBleedingSystem _bleeding = default!;
    [Dependency] private WoundHealingSystem _woundHealing = default!;
    [Dependency] private MobErrandSystem _errands = default!;

    /// <summary>How close a medic stands to treat or take hold of a patient, or to put them to bed.</summary>
    public const float Reach = 1.5f;

    /// <summary>Tries at taking hold of a patient it is taking somewhere before it lets them be.</summary>
    private const int MaxPullTries = 10;

    private static readonly TimeSpan ShockGap = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan DoseGap = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LineGap = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CprLength = TimeSpan.FromSeconds(10);

    /// <summary>How long a spent medipen lies on the floor before it is gone.</summary>
    private static readonly TimeSpan SpentPenLifetime = TimeSpan.FromMinutes(20);
    private static readonly SoundSpecifier ShockSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_zap.ogg");

    /// <summary>Refusals a surgeon may yet fix (blood, a heart): such a body goes to a bed, not the morgue.</summary>
    private static readonly HashSet<string> Fixable = new()
    {
        WolfmedRevivalSystem.NoBlood, WolfmedRevivalSystem.NoHeart, WolfmedRevivalSystem.PulsePresent,
        WolfmedRevivalSystem.TooCold,
    };

    /// <summary>How long a patient's care record outlasts the last entry in it; longer than any of its clocks.</summary>
    private static readonly TimeSpan CareMemory = TimeSpan.FromMinutes(3);

    /// <summary>How often care records of patients gone or long left alone are forgotten.</summary>
    private static readonly TimeSpan CarePruneGap = TimeSpan.FromSeconds(30);

    /// <summary>How long a paramedic leaves a patient with nowhere to go before it looks for a bed or drawer again.</summary>
    private static readonly TimeSpan NoRoomWait = TimeSpan.FromSeconds(30);

    /// <summary>How long a medic may go without getting nearer its patient, or their bed, before it gives them up.</summary>
    private static readonly TimeSpan StuckTime = TimeSpan.FromSeconds(30);

    [Dependency] private MobJobSystem _mobJobs = default!;

    /// <summary>How long a medic leaves be a patient it gave up on for want of a way to them.</summary>
    private static readonly TimeSpan PassOver = TimeSpan.FromSeconds(60);

    /// <summary>The priority of a body a paramedic has nowhere to take: after every living patient.</summary>
    private const int Unplaced = 6;

    /// <summary>What the medics have done for each patient lately.</summary>
    private readonly Dictionary<EntityUid, WGCrewPatientCare> _care = new();

    /// <summary>Scratch set for <see cref="CareGrids"/>.</summary>
    private readonly HashSet<EntityUid> _careGrids = new();

    /// <summary>Whether each grid has medical beds, as found this tick.</summary>
    private readonly Dictionary<EntityUid, bool> _medicalBedGrids = new();

    private GameTick _medicalBedsTick;

    private TimeSpan _nextCarePrune;
    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewMedicComponent, WGCrewMedicDoAfterEvent>(OnTreated);
        SubscribeLocalEvent<WGCrewMedicComponent, MobStateChangedEvent>(OnMedicState);
        SubscribeLocalEvent<WGCrewMedicComponent, ComponentShutdown>(OnMedicShutdown);
        SubscribeLocalEvent<WGCrewMedicComponent, Robust.Shared.Player.PlayerAttachedEvent>(
            (Entity<WGCrewMedicComponent> ent, ref Robust.Shared.Player.PlayerAttachedEvent _) => Release(ent));
        SubscribeLocalEvent<WGCrewMedicComponent, MobTraitsRemovedEvent>(
            (Entity<WGCrewMedicComponent> ent, ref MobTraitsRemovedEvent _) => Release(ent));
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ =>
        {
            _care.Clear();
            _operationChecks.Clear();
            _deadSince.Clear();
            _cloneTries.Clear();
            _nextCarePrune = TimeSpan.Zero;
            _accumulator = 0;
        });
        InitializeCloning();
        InitializeTable();
    }

    private void OnMedicState(Entity<WGCrewMedicComponent> medic, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Release(medic);
    }

    private void OnMedicShutdown(Entity<WGCrewMedicComponent> medic, ref ComponentShutdown args)
    {
        Release(medic);
        foreach (var supply in medic.Comp.Supplies.Values)
            QueueDel(supply);
        medic.Comp.Supplies.Clear();
        if (medic.Comp.Kit is { } kit)
            QueueDel(kit);
        medic.Comp.Kit = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 1f)
            return;

        _accumulator = 0f;
        var now = _timing.CurTime;
        PruneCare(now);
        var medics = EntityQueryEnumerator<WGCrewMedicComponent, WGCrewComponent>();
        while (medics.MoveNext(out var uid, out var medic, out var crew))
        {
            if (!_mobState.IsAlive(uid) || HasComp<Robust.Shared.Player.ActorComponent>(uid))
                continue;

            if (medic.Rank == WGCrewMedicRank.Surgeon)
                TickCloning((uid, medic), crew);

            if (medic.Patient is { } patient)
            {
                if (!StillCaring((uid, medic), patient))
                    Release((uid, medic));
                else if (Stuck((uid, medic), patient))
                    GiveUp((uid, medic), patient);
                else if (Hopeless((uid, medic), patient))
                {
                    // The failure lowers its drive for the job a while, so other work comes first.
                    _mobJobs.NoteFailure(uid, this);
                    GiveUp((uid, medic), patient);
                }
                // Nothing left it can give: the patient is let go until something can be done again.
                else if (!medic.Busy && Stage(uid) == WGCrewMedicStage.None)
                    Release((uid, medic));
            }

            if (medic.Patient == null && !_numob.Dozing(uid) && FindPatient((uid, medic), crew) is { } next)
                Assign((uid, medic), next);
        }
    }

    /// <summary>What the medics have done for a patient lately, or null when nothing is on record.</summary>
    public WGCrewPatientCare? CareOf(EntityUid patient)
    {
        return _care.TryGetValue(patient, out var care) ? care : null;
    }

    /// <summary>The patient's care record, made if there is none, kept for <see cref="CareMemory"/> from now.</summary>
    private WGCrewPatientCare Care(EntityUid patient)
    {
        if (!_care.TryGetValue(patient, out var care))
            _care[patient] = care = new WGCrewPatientCare();

        care.Until = _timing.CurTime + CareMemory;
        return care;
    }

    /// <summary>Whether a paramedic leaves this patient where they lie for now, nowhere having been free to take them.</summary>
    private bool NoRoom(EntityUid patient)
    {
        return CareOf(patient) is { } care && _timing.CurTime < care.NoRoomUntil;
    }

    /// <summary>Forgets the care records of patients gone or long left alone.</summary>
    private void PruneCare(TimeSpan now)
    {
        if (now < _nextCarePrune || _care.Count == 0)
            return;

        _nextCarePrune = now + CarePruneGap;
        foreach (var (patient, care) in _care.ToArray())
        {
            if (now >= care.Until || TerminatingOrDeleted(patient))
                _care.Remove(patient);
        }
    }

    /// <summary>
    /// Whether the medic has gone <see cref="StuckTime"/> without getting nearer where it is headed: its patient, or
    /// the bed or drawer it drags them to. Working on them, attending a pod or a table, or standing in reach of the goal
    /// all count as getting there.
    /// </summary>
    private bool Stuck(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        var comp = medic.Comp;
        var goal = Drags(medic.Owner, patient) && comp.Destination is { } heading && !TerminatingOrDeleted(heading) ? heading : patient;
        var occupied = !_mobJobs.IsWalking(medic, this) || comp.Busy || comp.Pod != null || comp.Table != null
            || _interaction.InRangeUnobstructed(medic.Owner, goal, Reach);
        return _mobJobs.Stalled(medic, "Medic", new EntityCoordinates(goal, default), StuckTime, occupied);
    }

    /// <summary>
    /// Whether the patient has got no better, neither less damage nor more blood, for
    /// <see cref="WGCrewMedicComponent.HopelessTime"/> of care, counted over every medic's visits on the patient's
    /// record. A pod, a table or a drag keeps its own limits.
    /// </summary>
    private bool Hopeless(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        var now = _timing.CurTime;
        var care = Care(patient);
        var damage = CompOrNull<DamageableComponent>(patient)?.TotalDamage.Float() ?? 0f;
        var blood = _bloodstream.GetBloodLevelPercentage(patient);
        var better = damage < care.BestDamage - 1f || blood > care.BestBlood + 0.01f;
        if (better)
        {
            care.BestDamage = Math.Min(care.BestDamage, damage);
            care.BestBlood = Math.Max(care.BestBlood, blood);
        }

        if (better || care.BetterSince == TimeSpan.Zero
            || medic.Comp.Pod != null || medic.Comp.Table != null || Drags(medic.Owner, patient))
        {
            care.BetterSince = now;
            return false;
        }

        if (now - care.BetterSince < medic.Comp.HopelessTime)
            return false;

        // The next medic to take them on starts a fresh count once the pass-over ends.
        care.BetterSince = TimeSpan.Zero;
        return true;
    }

    /// <summary>Drops a patient it can't get to, or can't get to their bed with, and leaves them be a while (numob's reject).</summary>
    private void GiveUp(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        _errands.Reject(medic.Owner, patient, PassOver);
        Log.Debug($"{ToPrettyString(medic.Owner)} gave up on {ToPrettyString(patient)}: no way to them.");
        Release(medic);
    }

    /// <summary>Whether the medic is leaving this patient be, having given up on reaching them.</summary>
    private bool PassedOver(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        return _errands.RejectedFor(medic.Owner, patient);
    }

    /// <summary>Gives a medic a patient, taking them from any other medic. What was done for the patient before stands.</summary>
    public void Assign(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        if (!_mobState.IsAlive(medic) || HasComp<Robust.Shared.Player.ActorComponent>(medic) || TerminatingOrDeleted(patient))
            return;

        if (_errands.Claimant(patient, MobClaimPurpose.Treatment) is { } other && other != medic.Owner
            && TryComp<WGCrewMedicComponent>(other, out var otherMedic))
            Release((other, otherMedic));

        Release(medic);
        var revision = medic.Comp.Revision + 1;
        if (!_errands.TryClaim(medic, patient, MobClaimPurpose.Treatment, revision: revision))
            return;

        medic.Comp.Patient = patient;
        medic.Comp.Operations = 0;
        medic.Comp.Revision = revision;
        _mobJobs.Invalidate(medic);
    }

    /// <summary>Lets the patient go: drops any treatment under way, lets go of them if dragging, and frees the claim.</summary>
    public void Release(Entity<WGCrewMedicComponent> medic)
    {
        LeaveTable(medic);
        if (medic.Comp.Treatment is { } treatment)
        {
            // Cleared first, so the cancelled do-after's event is seen as one it dropped.
            medic.Comp.Treatment = null;
            if (!TerminatingOrDeleted(medic.Owner) && _doAfter.IsRunning(treatment))
                _doAfter.Cancel(treatment);
        }

        if (medic.Comp.Patient is { } patient)
        {
            LetGo(medic.Owner, patient);

            _errands.Release(medic, patient, medic.Comp.Revision);
        }

        medic.Comp.Patient = null;
        medic.Comp.Destination = null;
        medic.Comp.Pod = null;
        medic.Comp.Operations = 0;
        medic.Comp.PullTries = 0;
        medic.Comp.Action = WGCrewMedicAction.None;
        medic.Comp.Part = null;
        _mobJobs.ClearProgress(medic, "Medic");
        _mobJobs.Invalidate(medic);
    }

    /// <summary>
    /// What the medic's patient needs of it now, read from how things stand: nothing is changed, so it can be asked
    /// as often as a plan is made.
    /// </summary>
    public WGCrewMedicStage Stage(EntityUid mob)
    {
        if (!TryComp<WGCrewMedicComponent>(mob, out var medic) || medic.Patient is not { } patient || TerminatingOrDeleted(patient)
            || !_errands.Owns(mob, patient, MobClaimPurpose.Treatment, medic.Revision))
            return WGCrewMedicStage.None;

        var onTable = medic.Table is { } table && OnTable(table, patient);

        // A treatment under way is seen through where it was started.
        if (medic.Busy)
            return onTable ? WGCrewMedicStage.Table : WGCrewMedicStage.Treat;

        if (medic.Pod is { } pod && InPod(pod, patient))
            return WGCrewMedicStage.Pod;

        if (onTable)
            return WGCrewMedicStage.Table;

        if (Drags(mob, patient))
            return WGCrewMedicStage.Carry;

        if (medic.Destination is { } heading && !TerminatingOrDeleted(heading) && !_container.IsEntityInContainer(patient))
            return WGCrewMedicStage.Hold;

        // Surgery comes before the slower care: only a shock and the bleeding can't wait for the bed or the pod.
        var ent = (mob, medic);
        var action = NextAction(ent, patient, out _);
        if (Urgent(action))
            return WGCrewMedicStage.Treat;

        if (NeedsTakingIn(ent, patient) && PickDestination(ent, patient) != null)
            return WGCrewMedicStage.TakeIn;

        if (SurgeryTarget(ent, patient) is var surgery and not WGCrewMedicStage.None)
            return surgery;

        // Nothing it can give here: the job rests so other work comes first. One in arrest is waited on between shocks.
        if (action == WGCrewMedicAction.None
            && !_mobState.IsDead(patient) && !_life.InArrest(patient))
            return WGCrewMedicStage.None;

        return WGCrewMedicStage.Treat;
    }

    /// <summary>A treatment that can't wait for the patient to be taken anywhere.</summary>
    private static bool Urgent(WGCrewMedicAction action)
    {
        return action is WGCrewMedicAction.Shock or WGCrewMedicAction.Tourniquet or WGCrewMedicAction.Dress;
    }

    /// <summary>Where the medic walks next: to the patient, or with the patient in tow to the bed or morgue.</summary>
    private bool Destination(EntityUid mob, out EntityCoordinates coordinates)
    {
        coordinates = default;
        if (!TryComp<WGCrewMedicComponent>(mob, out var medic) || medic.Patient is not { } patient || TerminatingOrDeleted(patient))
            return false;

        var goal = Drags(mob, patient) && medic.Destination is { } bed && !TerminatingOrDeleted(bed) ? bed : patient;
        coordinates = Transform(goal).Coordinates;
        return true;
    }

    /// <summary>
    /// The medic and its patient, when the patient still needs it, no treatment is under way and things stand at
    /// this stage. Otherwise false, with <paramref name="done"/> saying whether the step is over (it plans again) or
    /// waits on the treatment under way.
    /// </summary>
    private bool Ready(EntityUid mob, WGCrewMedicStage stage, out Entity<WGCrewMedicComponent> medic, out EntityUid patient, out bool done)
    {
        medic = default;
        patient = default;
        done = true;
        if (!TryComp<WGCrewMedicComponent>(mob, out var comp) || comp.Patient is not { } current)
            return false;

        medic = (mob, comp);
        patient = current;
        if (!StillCaring(medic, patient))
        {
            Release(medic);
            return false;
        }

        if (comp.Busy)
        {
            done = false;
            return false;
        }

        // Off the table by someone else's hand: its work there is over.
        if (comp.Table is { } table && !(comp.Pod is { } pod && InPod(pod, patient)) && !OnTable(table, patient))
            LeaveTable(medic);

        return Stage(mob) == stage;
    }

    /// <summary>
    /// One look at the autodoc its patient lies in: answers it when it waits for a part, starts its next run, or takes
    /// the patient out when it has nothing more to do. False while it stays to attend it.
    /// </summary>
    public bool AttendPod(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.Pod, out var medic, out var patient, out var done))
            return done;

        return medic.Comp.Pod is not { } pod || Attend(medic, pod, patient);
    }

    /// <summary>
    /// One look at the patient on its operating table: a shock or a dressing first, else the next step of the
    /// surgery, or the patient back to a bed when no work is left. False while it stays to work.
    /// </summary>
    public bool Operate(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.Table, out var medic, out var patient, out var done))
            return done;

        return AtTable(medic, patient);
    }

    /// <summary>
    /// With the patient in its arms at the bed, drawer, pod or table: sets them down and puts them in it. False when
    /// it stays to work on them there.
    /// </summary>
    public bool PutDown(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.Carry, out var medic, out var patient, out var done))
            return done;

        return Haul(medic, patient);
    }

    /// <summary>
    /// Headed somewhere with a patient who slipped its hold: with both in reach they are put there as they are,
    /// otherwise it takes hold again, and lets them be after a few tries.
    /// </summary>
    public bool TakeHoldAgain(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.Hold, out var medic, out var patient, out var done))
            return done;

        if (medic.Comp.Destination is not { } heading || !_interaction.InRangeUnobstructed(mob, patient, Reach))
            return true;

        // Up again before the pull took: a paramedic lets them walk rather than haul them to a bed.
        if (medic.Comp.Rank == WGCrewMedicRank.Paramedic && !IsDown(patient) && CareBed(heading))
        {
            Release(medic);
            return true;
        }

        if (_interaction.InRangeUnobstructed(mob, heading, Reach))
            return Arrive(medic, patient, heading);

        if (++medic.Comp.PullTries > MaxPullTries)
            Release(medic);
        else
            TakeHold(mob, patient);

        return true;
    }

    /// <summary>A paramedic at a downed patient: picks a free bed, or a morgue drawer for the dead, and takes hold of them.</summary>
    public bool TakeIn(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.TakeIn, out var medic, out var patient, out var done))
            return done;

        if (!_interaction.InRangeUnobstructed(mob, patient, Reach) || PickDestination(medic, patient) is not { } destination)
            return true;

        medic.Comp.Destination = destination;
        Say(medic, "wg-crew-medic-take-in");
        TakeHold(mob, patient);
        return true;
    }

    /// <summary>A surgeon at a bed patient the autodoc could help: takes them off the bed and to a free pod. False when it stays to attend it.</summary>
    public bool TakeToPod(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.ToPod, out var medic, out var patient, out var done))
            return done;

        if (!_interaction.InRangeUnobstructed(mob, patient, Reach) || !NeedsOperation(medic, patient, out var pod))
            return true;

        return TakeToPod(medic, patient, pod.Value);
    }

    /// <summary>A surgeon with no pod free: takes the bed patient to a free operating table. False when it stays to work there.</summary>
    public bool TakeToTable(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.ToTable, out var medic, out var patient, out var done))
            return done;

        if (!_interaction.InRangeUnobstructed(mob, patient, Reach) || !NeedsTable(medic, patient, out var table))
            return true;

        return TakeToTable(medic, patient, table.Value);
    }

    /// <summary>
    /// At the patient: starts the next treatment they need, by urgency, and lets them go when nothing it can do here
    /// would help. False while a treatment is under way.
    /// </summary>
    public bool Tend(EntityUid mob)
    {
        if (!Ready(mob, WGCrewMedicStage.Treat, out var medic, out var patient, out var done))
            return done;

        if (!_interaction.InRangeUnobstructed(mob, patient, Reach))
            return true;

        // Nowhere free to take them: what can be done here is done, then they wait until a bed or drawer may be free.
        var action = NextAction(medic, patient, out var part);
        if (!Urgent(action) && NeedsTakingIn(medic, patient))
            Care(patient).NoRoomUntil = _timing.CurTime + NoRoomWait;

        if (action == WGCrewMedicAction.None)
        {
            Release(medic);
            return true;
        }

        Start(medic, patient, action, part);
        return false;
    }

    /// <summary>
    /// The next treatment a medic would give this patient, by urgency, with the body part it is for. None when nothing
    /// it can do here would help. The clocks are the patient's, whichever medic last treated them.
    /// </summary>
    public WGCrewMedicAction NextAction(Entity<WGCrewMedicComponent> medic, EntityUid patient, out EntityUid? part)
    {
        part = null;
        var now = _timing.CurTime;
        var care = CareOf(patient);
        var dead = _mobState.IsDead(patient);
        if (dead || _life.InArrest(patient))
        {
            var refusal = _revival.GetRefusal(patient);
            if (refusal == null && now >= (care?.NextShock ?? TimeSpan.Zero)
                && (medic.Comp.Rank == WGCrewMedicRank.Surgeon || (care?.Shocks ?? 0) < medic.Comp.ShocksOnSite || OnBed(patient)))
                return WGCrewMedicAction.Shock;
            if (!dead && _revival.GetCprKind(medic, patient) != WolfmedCprKind.None)
                return WGCrewMedicAction.Cpr;
        }

        if (BleedAction(patient, false, out part) is { } bleed)
            return bleed;

        if (dead)
            return WGCrewMedicAction.None;

        if (_bloodstream.GetBloodLevelPercentage(patient) < medic.Comp.LowBlood
            && NeedsItem(medic, patient, medic.Comp.Bloodpack))
            return WGCrewMedicAction.Blood;

        if (Unconscious(patient) && now >= (care?.NextStimulant ?? TimeSpan.Zero))
            return WGCrewMedicAction.Stimulant;

        if (_toxin.GetLoad(patient) > medic.Comp.ToxinLoad && now >= (care?.NextAntitoxin ?? TimeSpan.Zero))
            return WGCrewMedicAction.Antitoxin;

        if (medic.Comp.BrutePen != null && GroupDamage(patient, "Brute") >= medic.Comp.PenDamage
            && now >= (care?.NextBrutePen ?? TimeSpan.Zero))
            return WGCrewMedicAction.BrutePen;

        if (medic.Comp.BurnPen != null && GroupDamage(patient, "Burn") >= medic.Comp.PenDamage
            && now >= (care?.NextBurnPen ?? TimeSpan.Zero))
            return WGCrewMedicAction.BurnPen;

        // The serious cases are the surgeon's once they are in bed or being carried there; one on their feet is patched up here.
        if (medic.Comp.Rank == WGCrewMedicRank.Paramedic && Serious(medic.Comp, patient) && (IsDown(patient) || OnBed(patient)))
            return WGCrewMedicAction.None;

        if (NeedsItem(medic, patient, medic.Comp.Brutepack))
            return WGCrewMedicAction.Brute;
        if (NeedsItem(medic, patient, medic.Comp.Suture))
            return WGCrewMedicAction.Suture;
        if (NeedsItem(medic, patient, medic.Comp.Ointment))
            return WGCrewMedicAction.Burn;
        if (NeedsItem(medic, patient, medic.Comp.Bloodpack))
            return WGCrewMedicAction.Blood;

        return WGCrewMedicAction.None;
    }

    private void Start(Entity<WGCrewMedicComponent> medic, EntityUid patient, WGCrewMedicAction action, EntityUid? part)
    {
        var delay = TimeSpan.FromSeconds(action switch
        {
            WGCrewMedicAction.Shock => 4,
            WGCrewMedicAction.Cpr => 6,
            WGCrewMedicAction.Stimulant or WGCrewMedicAction.Antitoxin or WGCrewMedicAction.BrutePen or WGCrewMedicAction.BurnPen => 2,
            _ => 3,
        });

        if (!TryStartTreatment(medic, patient, delay, action))
            return;

        medic.Comp.Part = part;
        Say(medic, "wg-crew-medic-arrive");
        _popup.PopupEntity(Loc.GetString($"wg-crew-medic-doing-{action.ToString().ToLowerInvariant()}",
            ("medic", medic.Owner), ("patient", patient)), patient, PopupType.Small);
    }

    /// <summary>Starts a treatment's do-after on the patient and marks it under way. False when it could not start.</summary>
    private bool TryStartTreatment(Entity<WGCrewMedicComponent> medic, EntityUid patient, TimeSpan delay, WGCrewMedicAction action)
    {
        var args = new DoAfterArgs(EntityManager, medic, delay, new WGCrewMedicDoAfterEvent(), medic, target: patient)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 2f,
            NeedHand = false,
            BlockDuplicate = true,
        };

        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        medic.Comp.Treatment = id;
        medic.Comp.Action = action;
        return true;
    }

    private void OnTreated(Entity<WGCrewMedicComponent> medic, ref WGCrewMedicDoAfterEvent args)
    {
        // Only the treatment under way is its to finish; a do-after left from one it dropped changes nothing.
        if (medic.Comp.Treatment != args.DoAfter.Id)
            return;

        var action = medic.Comp.Action;
        var part = medic.Comp.Part;
        medic.Comp.Treatment = null;
        medic.Comp.Action = WGCrewMedicAction.None;
        medic.Comp.Part = null;
        if (args.Cancelled || args.Handled || medic.Comp.Patient is not { } patient || args.Target != patient || TerminatingOrDeleted(patient)
            || !_errands.Owns(medic, patient, MobClaimPurpose.Treatment, medic.Comp.Revision))
            return;

        args.Handled = true;
        if (!Treat(medic, patient, action, part))
            return;

        medic.Comp.Last = action;
        var ev = new WGCrewTreatedEvent(medic, patient, action);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Gives one treatment. False when it turned out there was nothing to do.</summary>
    private bool Treat(Entity<WGCrewMedicComponent> medic, EntityUid patient, WGCrewMedicAction action, EntityUid? part)
    {
        var now = _timing.CurTime;
        switch (action)
        {
            case WGCrewMedicAction.Shock:
                var shocked = Care(patient);
                shocked.Shocks++;
                shocked.NextShock = now + ShockGap;
                _audio.PlayPvs(ShockSound, patient);
                var revived = _revival.TryDefibrillate(patient, out var line);
                _chat.TrySendInGameICMessage(medic, _revival.LocalizeLine(patient, line), InGameICChatType.Speak, ChatTransmitRange.Normal);
                if (revived)
                {
                    shocked.Shocks = 0;
                    OfferReturn(patient);
                }

                return true;
            case WGCrewMedicAction.Cpr:
                // A medic or a patient without lungs makes it chest compressions alone.
                var kind = _revival.GetCprKind(medic, patient);
                return kind != WolfmedCprKind.None && _revival.StartCpr(patient, CprLength, kind == WolfmedCprKind.Full);
            case WGCrewMedicAction.Tourniquet:
                return part is { } limb && _tourniquet.Apply(patient, limb);
            case WGCrewMedicAction.Dress:
                return Heal(medic, patient, part, medic.Comp.Gauze);
            case WGCrewMedicAction.Stimulant:
                Care(patient).NextStimulant = now + DoseGap;
                return InjectPen(medic, patient, medic.Comp.StimulantPen) || Inject(patient, medic.Comp.Stimulant, medic.Comp.Dose);
            case WGCrewMedicAction.Antitoxin:
                Care(patient).NextAntitoxin = now + DoseGap;
                return InjectPen(medic, patient, medic.Comp.AntitoxinPen) || Inject(patient, medic.Comp.Antitoxin, medic.Comp.Dose);
            case WGCrewMedicAction.BrutePen:
                Care(patient).NextBrutePen = now + DoseGap;
                return InjectPen(medic, patient, medic.Comp.BrutePen);
            case WGCrewMedicAction.BurnPen:
                Care(patient).NextBurnPen = now + DoseGap;
                return InjectPen(medic, patient, medic.Comp.BurnPen);
            case WGCrewMedicAction.Brute:
                return Heal(medic, patient, null, medic.Comp.Brutepack);
            case WGCrewMedicAction.Burn:
                return Heal(medic, patient, null, medic.Comp.Ointment);
            case WGCrewMedicAction.Blood:
                return Heal(medic, patient, null, medic.Comp.Bloodpack);
            case WGCrewMedicAction.Suture:
                return Heal(medic, patient, null, medic.Comp.Suture);
            case WGCrewMedicAction.TableSurgery:
                return FinishStep(medic, patient);
            default:
                return false;
        }
    }

    /// <summary>The revived player's ghost is asked back into the body, as the defibrillator does.</summary>
    private void OfferReturn(EntityUid patient)
    {
        if (_mind.TryGetMind(patient, out _, out var mind)
            && mind.UserId is { } user
            && _player.TryGetSessionById(user, out var session)
            && mind.CurrentEntity != patient)
            _eui.OpenEui(new ReturnToBodyEui(mind, _mind, _player), session);
    }

    private bool Heal(Entity<WGCrewMedicComponent> medic, EntityUid patient, EntityUid? part, EntProtoId item)
    {
        if (Supply(medic, item) is not { } supply || !TryComp<HealingComponent>(supply, out var healing))
            return false;

        return _woundHealing.TryApplyHealing(patient, part, (supply, healing), medic, out _, out _);
    }

    private bool Inject(EntityUid patient, string reagent, float amount)
    {
        return _bloodstream.TryAddToChemicals(patient, new Solution(reagent, FixedPoint2.New(amount)));
    }

    /// <summary>Uses a real medipen on the patient and drops the spent pen on the floor beside them.</summary>
    private bool InjectPen(Entity<WGCrewMedicComponent> medic, EntityUid patient, EntProtoId? pen)
    {
        if (pen is not { } proto)
            return false;

        var item = Spawn(proto, _transform.GetMapCoordinates(medic));
        if (!TryComp<HyposprayComponent>(item, out var hypo) || !_hypospray.TryDoInject((item, hypo), patient, medic))
        {
            QueueDel(item);
            return false;
        }

        _transform.DropNextTo(item, _container.IsEntityInContainer(patient) ? medic.Owner : patient);
        // A spent pen is rubbish for the janitors to bin, and doesn't pile up for the whole round if there are none.
        EntityManager.System<Content.Shared.Tag.TagSystem>().AddTag(item, "Trash");
        EnsureComp<Robust.Shared.Spawners.TimedDespawnComponent>(item).Lifetime = (float) SpentPenLifetime.TotalSeconds;
        return true;
    }

    /// <summary>The patient's damage in one damage group.</summary>
    private float GroupDamage(EntityUid patient, string group)
    {
        return TryComp<DamageableComponent>(patient, out var damageable) && damageable.DamagePerGroup.TryGetValue(group, out var amount)
            ? amount.Float()
            : 0f;
    }

    /// <summary>One of the medic's endless healing items, kept off the map.</summary>
    private EntityUid? Supply(Entity<WGCrewMedicComponent> medic, EntProtoId item)
    {
        if (medic.Comp.Supplies.TryGetValue(item, out var held) && !TerminatingOrDeleted(held))
            return held;

        var spawned = Spawn(item, MapCoordinates.Nullspace);
        medic.Comp.Supplies[item] = spawned;
        return spawned;
    }

    private bool NeedsItem(Entity<WGCrewMedicComponent> medic, EntityUid patient, EntProtoId item)
    {
        return Supply(medic, item) is { } supply
               && TryComp<HealingComponent>(supply, out var healing)
               && TryComp<DamageableComponent>(patient, out var damageable)
               && _healing.IsWoundDamaged((patient, damageable), healing, null);
    }

    /// <summary>
    /// A paramedic's patient is carried to Medical when downed and not already in a bed or the morgue. Someone on their
    /// feet is treated where they stand however hurt, and never dragged off.
    /// </summary>
    public bool NeedsTakingIn(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        return medic.Comp.Rank == WGCrewMedicRank.Paramedic
               && !OnBed(patient)
               && !_container.IsEntityInContainer(patient)
               && IsDown(patient);
    }

    /// <summary>
    /// Whether a patient has walked off: on their feet, out of bed, out of its hands and reach, and not asking for help.
    /// A patient who leaves is let go; staying is their choice. One it got back on their feet who is still beside it
    /// has not left.
    /// </summary>
    private bool WalkedOff(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        return !IsDown(patient) && !OnBed(patient) && !_container.IsEntityInContainer(patient)
               && !_interaction.InRangeUnobstructed(medic.Owner, patient, Reach)
               && !Drags(medic.Owner, patient) && !medic.Comp.Busy && Priority(patient, false) == null
               && (medic.Comp.Table is not { } table || !OnTable(table, patient));
    }

    /// <summary>
    /// Where to take a patient: the unrevivable dead to a free morgue drawer, everyone else to the nearest free bed
    /// that heals, on the medic's home grid. Null when there is none.
    /// </summary>
    private EntityUid? PickDestination(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        if (!TryComp<WGCrewComponent>(medic, out var crew) || _crew.HomeGrid(medic, crew) is not { } home)
            return null;

        var reserved = new HashSet<EntityUid>();
        var others = EntityQueryEnumerator<WGCrewMedicComponent>();
        while (others.MoveNext(out var other, out var otherMedic))
        {
            if (other != medic.Owner && otherMedic.Destination is { } taken)
                reserved.Add(taken);
        }

        var from = _transform.GetMapCoordinates(patient);
        var morgue = _mobState.IsDead(patient) && _revival.GetRefusal(patient) is { } refusal && !Fixable.Contains(refusal);
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        if (morgue)
        {
            var drawers = EntityQueryEnumerator<MorgueComponent, TransformComponent>();
            while (drawers.MoveNext(out var uid, out _, out var xform))
            {
                if (DrawerTakes(uid, patient))
                    Consider(uid, xform);
            }
        }
        else
        {
            var beds = EntityQueryEnumerator<HealOnBuckleComponent, StrapComponent, TransformComponent>();
            while (beds.MoveNext(out var uid, out _, out var strap, out var xform))
            {
                if (strap.BuckledEntities.Count == 0 && !HasComp<OperatingTableComponent>(uid) && CareBed(uid))
                    Consider(uid, xform);
            }
        }

        return best;

        void Consider(EntityUid uid, TransformComponent xform)
        {
            if (xform.GridUid != home || !xform.Anchored || reserved.Contains(uid))
                return;

            var distance = (_transform.GetMapCoordinates(uid, xform).Position - from.Position).Length();
            if (distance >= bestDistance)
                return;

            best = uid;
            bestDistance = distance;
        }
    }

    /// <summary>Whether a morgue drawer is shut and has room for this body.</summary>
    private bool DrawerTakes(EntityUid drawer, EntityUid body)
    {
        return !_storage.IsOpen(drawer) && _storage.CanInsert(body, drawer);
    }

    /// <summary>At the bed or morgue: lets go and puts the patient in it. Done with it, unless the bed is its to work.</summary>
    private bool Haul(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        if (medic.Comp.Destination is not { } destination || TerminatingOrDeleted(destination))
        {
            Release(medic);
            return true;
        }

        // Back on their feet on the way to a bed: a paramedic lets them walk. Surgery and the morgue still need taking.
        if (medic.Comp.Rank == WGCrewMedicRank.Paramedic && !IsDown(patient) && CareBed(destination))
        {
            LetGo(medic.Owner, patient);
            Release(medic);
            return true;
        }

        if (!_interaction.InRangeUnobstructed(medic.Owner, destination, Reach))
            return true;

        LetGo(medic.Owner, patient);
        return Arrive(medic, patient, destination);
    }

    /// <summary>
    /// With the patient at the bed, morgue drawer or autodoc (or both within its reach): puts them in it. Done with them
    /// then, unless it is the pod it attends.
    /// </summary>
    private bool Arrive(Entity<WGCrewMedicComponent> medic, EntityUid patient, EntityUid destination)
    {
        if (TryComp<AutodocComponent>(destination, out var autodoc))
            return Deliver(medic, patient, (destination, autodoc));

        if (HasComp<OperatingTableComponent>(destination))
        {
            medic.Comp.Destination = null;
            _transform.SetCoordinates(patient, Transform(destination).Coordinates);
            if (_buckle.TryBuckle(patient, medic, destination, popup: false))
            {
                medic.Comp.Table = destination;
                return false;
            }

            Release(medic);
            return true;
        }

        if (HasComp<MorgueComponent>(destination))
        {
            // Someone may have opened or filled the drawer on the way.
            if (!DrawerTakes(destination, patient))
            {
                Release(medic);
                return true;
            }

            _storage.Insert(patient, destination);
        }
        else
        {
            // The patient trails a pace behind and the bed may be out of their reach: they are laid on it.
            _transform.SetCoordinates(patient, Transform(destination).Coordinates);
            _buckle.TryBuckle(patient, medic, destination, popup: false);
        }

        Say(medic, "wg-crew-medic-delivered");
        Release(medic);
        return true;
    }

    /// <summary>Whether a medic should still be with this patient: someone to help, and nobody else has them.</summary>
    private bool StillCaring(Entity<WGCrewMedicComponent> medic, EntityUid patient)
    {
        if (TerminatingOrDeleted(patient) || !_mobState.IsAlive(medic)
            || !_errands.Owns(medic, patient, MobClaimPurpose.Treatment, medic.Comp.Revision))
            return false;

        if (medic.Comp.Pod is { } pod && InPod(pod, patient) || medic.Comp.Table is { } table && OnTable(table, patient))
            return true;

        if (HeldByOther(medic.Owner, patient))
            return false;

        // The ships may have undocked, or the patient been barred or turned on the crew, since it took them.
        if (!TryComp<WGCrewComponent>(medic, out var crew) || _crew.HomeGrid(medic, crew) is not { } home
            || Transform(patient).GridUid is not { } grid || !CareGrids(home).Contains(grid) || !MayTreat(medic, patient, home))
            return false;

        if (WalkedOff(medic, patient))
        {
            Say(medic, "wg-crew-medic-walked-off");
            return false;
        }

        if (Drags(medic, patient) || medic.Comp.Busy || medic.Comp.Destination != null)
            return true;

        return !_container.IsEntityInContainer(patient)
               && (NextAction(medic, patient, out _) != WGCrewMedicAction.None || (NeedsTakingIn(medic, patient) && !NoRoom(patient))
                   || SurgeryTarget(medic, patient) != WGCrewMedicStage.None);
    }

    /// <summary>The grids a medic works: its home grid and the ships docked to it. Refilled on each call.</summary>
    private HashSet<EntityUid> CareGrids(EntityUid home)
    {
        _careGrids.Clear();
        _careGrids.Add(home);
        foreach (var dock in _docking.GetDocks(home))
        {
            if (dock.Comp.DockedWith is { } other && Transform(other).GridUid is { } grid)
                _careGrids.Add(grid);
        }

        return _careGrids;
    }

    /// <summary>
    /// The patient most in need of this medic, on its home grid or a ship docked to it. Someone waiting for a free bed or
    /// drawer is taken only for what can be done where they lie, and a body in that wait comes after the living.
    /// </summary>
    private EntityUid? FindPatient(Entity<WGCrewMedicComponent> medic, WGCrewComponent crew)
    {
        if (_crew.HomeGrid(medic, crew) is not { } home)
            return null;

        var grids = CareGrids(home);
        bool? surgeonOnDuty = null;
        var from = _transform.GetMapCoordinates(medic);
        EntityUid? best = null;
        var bestScore = (int.MaxValue, float.MaxValue);
        ListBodies();
        foreach (var grid in grids)
        {
            if (_bodies.TryGetValue(grid, out var aboard))
                _aboard.AddRange(aboard);
        }

        foreach (var patient in _aboard)
        {
            if (patient == medic.Owner || TerminatingOrDeleted(patient) || UnderCare(patient) || PassedOver(medic, patient) || !MayTreat(medic, patient, home))
                continue;

            var onBed = OnBed(patient);
            var priority = Priority(patient, onBed);
            if (priority == null)
                continue;

            // A surgeon works the beds; a paramedic leaves the serious ones there to it.
            if (medic.Comp.Rank == WGCrewMedicRank.Surgeon
                    ? !onBed
                    : onBed && (surgeonOnDuty ??= SurgeonOnDuty(home)) && Serious(medic.Comp, patient))
                continue;

            var noRoom = NoRoom(patient);
            if (NextAction(medic, patient, out _) == WGCrewMedicAction.None && (noRoom || !NeedsTakingIn(medic, patient))
                && SurgeryTarget(medic, patient) == WGCrewMedicStage.None)
                continue;

            if (noRoom && _mobState.IsDead(patient))
                priority = Unplaced;

            var distance = (_transform.GetMapCoordinates(patient).Position - from.Position).Length();
            var score = (priority.Value, distance);
            if (score.CompareTo(bestScore) >= 0)
                continue;

            best = patient;
            bestScore = score;
        }

        _aboard.Clear();
        return best;
    }

    private readonly Dictionary<EntityUid, List<EntityUid>> _bodies = new();
    private readonly List<EntityUid> _aboard = new();
    private GameTick _bodiesTick;

    /// <summary>
    /// Lists the bodies on each grid once for all the medics that look for a patient on a tick, who each used to walk
    /// every body on the server.
    /// </summary>
    private void ListBodies()
    {
        _aboard.Clear();
        if (_bodiesTick == _timing.CurTick)
            return;

        _bodiesTick = _timing.CurTick;
        foreach (var (grid, bodies) in _bodies)
        {
            if (bodies.Count == 0)
                _bodies.Remove(grid);
            else
                bodies.Clear();
        }

        var query = EntityQueryEnumerator<WoundHostComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is not { } grid)
                continue;

            if (!_bodies.TryGetValue(grid, out var aboard))
                _bodies[grid] = aboard = new List<EntityUid>();
            aboard.Add(uid);
        }
    }

    /// <summary>
    /// How urgently a body calls for a medic, lowest first, or null when nothing calls one to them: the dead and the
    /// arrested, the unconscious, the downed and bleeding, the downed, a call for help, a bed in Medical.
    /// </summary>
    private int? Priority(EntityUid patient, bool onBed)
    {
        if (_mobState.IsDead(patient) || _life.InArrest(patient))
            return 0;
        if (Unconscious(patient))
            return 1;
        if (IsDown(patient))
            return _life.GetBleedRate(patient) > 0f ? 2 : 3;
        if (_callForHelp.IsFlagged(patient) || WantsMedic(patient))
            return 4;
        return onBed ? 5 : null;
    }

    private bool MayTreat(Entity<WGCrewMedicComponent> medic, EntityUid patient, EntityUid home)
    {
        if (_container.IsEntityInContainer(patient) || HeldByOther(medic.Owner, patient))
            return false;

        // Nobody who attacked it lately.
        if (_crew.HasGrudge(medic.Owner, patient))
            return false;

        // Nor an enemy of its own, such as a boarder the crew shot down, unless the ship's command says otherwise.
        var ev = new WGCrewMayTreatEvent(medic, patient) { Refused = _weapons.IsEnemy(medic, patient) || FromRaiders(medic, patient) };
        RaiseLocalEvent(home, ref ev);
        return !ev.Refused;
    }

    /// <summary>
    /// Whether the patient is an NPC whose side fights the medic's. Traders have no quarrel with Reavers, but Reavers have
    /// one with them. Only the sides count: what one patient holds against this medic is no reason to leave a peaceful
    /// crew's hurt lying. A corpse carried off its ship is no longer crew, so this goes by its brain.
    /// </summary>
    private bool FromRaiders(EntityUid medic, EntityUid patient)
    {
        return HasComp<HTNComponent>(patient) && !HasComp<Robust.Shared.Player.ActorComponent>(patient)
            && _weapons.IsFactionEnemy(patient, medic);
    }

    private bool SurgeonOnDuty(EntityUid home)
    {
        var medics = EntityQueryEnumerator<WGCrewMedicComponent, WGCrewComponent>();
        while (medics.MoveNext(out var uid, out var medic, out var crew))
        {
            if (medic.Rank == WGCrewMedicRank.Surgeon && _mobState.IsAlive(uid) && _crew.HomeGrid(uid, crew) == home)
                return true;
        }

        return false;
    }

    /// <summary>Lying in a bed in Medical; on a grid with no medical beds, in any bed that heals.</summary>
    public bool OnBed(EntityUid patient)
    {
        return CompOrNull<BuckleComponent>(patient)?.BuckledTo is { } strap && CareBed(strap);
    }

    /// <summary>
    /// A bed a patient is taken to: a medical bed (<see cref="WGMedicalBedComponent"/>), or any bed that heals on a grid
    /// that has none, so a ship mapped with plain beds still has somewhere.
    /// </summary>
    private bool CareBed(EntityUid bed)
    {
        if (HasComp<WGMedicalBedComponent>(bed))
            return true;

        return HasComp<HealOnBuckleComponent>(bed) && Transform(bed).GridUid is { } grid && !HasMedicalBeds(grid);
    }

    /// <summary>Whether an anchored medical bed stands on the grid. Worked out once per grid per tick.</summary>
    private bool HasMedicalBeds(EntityUid grid)
    {
        var tick = _timing.CurTick;
        if (tick != _medicalBedsTick)
        {
            _medicalBedGrids.Clear();
            _medicalBedsTick = tick;
        }

        if (_medicalBedGrids.TryGetValue(grid, out var has))
            return has;

        has = false;
        var beds = EntityQueryEnumerator<WGMedicalBedComponent, TransformComponent>();
        while (beds.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
            {
                has = true;
                break;
            }
        }

        _medicalBedGrids[grid] = has;
        return has;
    }

    private bool Unconscious(EntityUid patient)
    {
        return _mobState.IsCritical(patient)
               || CompOrNull<WolfmedConsciousnessComponent>(patient)?.State == WolfmedConsciousness.Unconscious;
    }

    /// <summary>Whether a medic has this patient on its hands.</summary>
    public bool UnderCare(EntityUid patient) => _errands.Claimant(patient, MobClaimPurpose.Treatment) != null;

    /// <summary>Whether a body is down: critical or dead, or downed or out by Wolfmed's consciousness.</summary>
    public bool IsDown(EntityUid patient)
    {
        return _mobState.IsIncapacitated(patient)
               || CompOrNull<WolfmedConsciousnessComponent>(patient)?.State is WolfmedConsciousness.Downed or WolfmedConsciousness.Unconscious;
    }

    private bool Serious(WGCrewMedicComponent medic, EntityUid patient)
    {
        return CompOrNull<DamageableComponent>(patient) is { } damageable
               && damageable.TotalDamage > FixedPoint2.New(medic.SeriousDamage);
    }

    private void Say(Entity<WGCrewMedicComponent> medic, string key)
    {
        var now = _timing.CurTime;
        if (now < medic.Comp.NextLine)
            return;

        medic.Comp.NextLine = now + LineGap;
        _chat.TrySendInGameICMessage(medic, Loc.GetString($"{key}-{_random.Next(1, 4)}"), InGameICChatType.Speak, ChatTransmitRange.Normal);
    }
}

/// <summary>What a medic's patient needs of it now.</summary>
public enum WGCrewMedicStage : byte
{
    /// <summary>No patient.</summary>
    None,

    /// <summary>The patient is in its arms or in tow: to the bed, drawer, pod or table it is taking them to.</summary>
    Carry,

    /// <summary>The patient lies in the autodoc it attends.</summary>
    Pod,

    /// <summary>The patient lies on the operating table it works at.</summary>
    Table,

    /// <summary>It is taking the patient somewhere but has lost its hold of them.</summary>
    Hold,

    /// <summary>A downed patient a paramedic has a free bed or drawer for.</summary>
    TakeIn,

    /// <summary>A bed patient the surgeon has a free autodoc for.</summary>
    ToPod,

    /// <summary>A bed patient the surgeon has a free operating table for, no pod being free.</summary>
    ToTable,

    /// <summary>Whatever can be done where the patient lies: a treatment to start or see through.</summary>
    Treat,
}
