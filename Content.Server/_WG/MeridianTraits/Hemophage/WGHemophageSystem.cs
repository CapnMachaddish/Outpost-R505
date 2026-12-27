using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Chat.Managers;
using Content.Server.Popups;
using Content.Server._WG.Activity;
using Content.Server._WG.BloodChemistry;
using Content.Server._WG.InnateOrgans;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Part;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>
/// Runs a hemophage: settling in the tumor it was built with, the tumor's hunger by activity and its stages, the reserve past a full
/// bloodstream, and death when the pool runs dry. Blood intake, abilities, diet and feeding are in the partial files.
/// </summary>
public sealed partial class WGHemophageSystem : SharedWGHemophageSystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private InnateOrganSystem _innate = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private WGActivitySystem _activity = default!;
    [Dependency] private WGBloodMealSystem _meals = default!;
    [Dependency] private WGTumorCorruptionSystem _corruption = default!;
    [Dependency] private WolfmedLifeSystem _wolfmedLife = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    /// <summary>Chance per second of the flavour convulsion while critically low on blood.</summary>
    private const float ConvulseChance = 0.075f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHemophageTumorComponent, InnateOrganBuiltEvent>(OnTumorBuilt);
        SubscribeLocalEvent<WGHemophageTumorComponent, InnateOrganWorkingEvent>(OnTumorWorking);
        SubscribeLocalEvent<WGHemophageTumorComponent, OrganAddedToBodyEvent>(OnTumorAdded);
        SubscribeLocalEvent<WGHemophageTumorComponent, OrganRemovedFromBodyEvent>(OnTumorRemoved);
        SubscribeLocalEvent<WGHemophageComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGHemophageComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHemophageComponent, WGHemophageBloodAlertEvent>(OnBloodAlertClicked);
        SubscribeLocalEvent<WGHemophageComponent, WGHemophageMealAlertEvent>(OnMealAlertClicked);
        SubscribeLocalEvent<WGHemophageComponent, WGMailGoodiesEvent>(OnMailGoodies);
        InitializeAbilities();
        InitializeDiet();
        InitializeDrain();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateNatives();
        UpdatePendingIngestion();
        UpdateAsks();

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGHemophageComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var comp, out var blood))
        {
            if (now < comp.NextUpdate)
                continue;

            comp.NextUpdate = now + UpdateInterval;
            Tick((uid, comp, blood), (float) UpdateInterval.TotalSeconds);
        }
    }

    private void Tick(Entity<WGHemophageComponent, BloodstreamComponent> ent, float seconds)
    {
        var (uid, comp, blood) = ent;
        if (_mobState.IsDead(uid))
            return;

        FixedPoint2 normalVolume = blood.BloodMaxVolume;
        var normal = normalVolume.Float();
        var now = _timing.CurTime;

        if (comp.SatiatedUntil is { } satiated && now >= satiated)
        {
            comp.SatiatedUntil = null;
            _alerts.ClearAlert(uid, comp.SatiatedAlert);
        }

        AbsorbBlood(ent);
        TickAbilities(ent, seconds);
        TickClots(ent);
        TickBloodWarmth(ent, seconds);
        TickNausea(ent, seconds);

        TickDrain(ent, normal, seconds);
        TickMaster(ent, seconds);
        TopUp(ent);

        var ratio = TotalBlood(ent).Float() / normal;
        if (ratio <= comp.DeathRatio)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-ran-out"), uid, uid, PopupType.LargeCaution);
            _adminLog.Add(LogType.Damaged, LogImpact.High, $"{ToPrettyString(uid):player} starved to death from lack of blood caused by their tumor.");
            _wolfmedLife.Kill(uid);
            return;
        }

        if (ratio < comp.ConvulseRatio && _random.Prob(ConvulseChance * seconds))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-convulse", ("target", uid)), uid,
                Filter.PvsExcept(uid), true, PopupType.MediumCaution);
        }

        UpdateHunger((uid, comp), ratio);
        UpdateBloodAlert(ent);
        UpdateStatusAlerts((uid, comp));
    }

    #region Hunger

    /// <summary>Blood the tumor uses per second, as a fraction of a normal bloodstream, for how hard the body works.</summary>
    public float DrainRate(EntityUid uid, WGHemophageComponent comp)
    {
        var perMinute = WGHemophageMath.Interpolate(_activity.GetLevel(uid), comp.DrainLevels, comp.DrainPerMinute);
        if (comp.Dormant)
            perMinute /= comp.DormantDrainDivisor;
        if (comp.SatiatedUntil != null)
            perMinute *= comp.SatiatedDrainMultiplier;
        if (TryComp<WGBloodMealDrainModifierComponent>(uid, out var modifier))
            perMinute *= modifier.Multiplier;

        return Math.Clamp(perMinute, 0f, comp.DrainCeilingPerMinute) / 60f;
    }

    /// <summary>
    /// Takes the tumor's drain for <paramref name="seconds"/>. The pool moves in hundredths of a unit, so the fraction
    /// left over is carried to the next tick and the drain over time matches the rate at any activity.
    /// </summary>
    private void TickDrain(Entity<WGHemophageComponent, BloodstreamComponent> ent, float normal, float seconds)
    {
        var comp = ent.Comp1;
        var owed = comp.DrainCarry + DrainRate(ent.Owner, comp) * normal * seconds;
        var taken = FixedPoint2.New(owed);
        comp.DrainCarry = MathF.Max(0f, owed - taken.Float());
        RemoveBlood(ent, taken);
    }

    /// <summary>The hunger stage of a hemophage's pool now.</summary>
    public WGHemophageHunger GetHunger(Entity<WGHemophageComponent, BloodstreamComponent> ent)
    {
        // A copy first: calling a method on the bloodstream's own field is an access the component forbids.
        var bloodMax = ent.Comp2.BloodMaxVolume;
        var normal = bloodMax.Float();
        var ratio = normal > 0f ? TotalBlood(ent).Float() / normal : 0f;
        return WGHemophageMath.Stage(ratio, ent.Comp1.SatedRatio, ent.Comp1.FedRatio, ent.Comp1.HungryRatio);
    }

    /// <summary>The hunger stage of a hemophage's pool now; false for anyone else.</summary>
    public bool TryGetHunger(EntityUid uid, out WGHemophageHunger hunger)
    {
        hunger = WGHemophageHunger.Fed;
        if (!TryComp<WGHemophageComponent>(uid, out var comp) || !TryComp<BloodstreamComponent>(uid, out var blood))
            return false;

        hunger = GetHunger((uid, comp, blood));
        return true;
    }

    /// <summary>Whether the pool is too low for the blood-spending powers: starving, below a full bloodstream.</summary>
    private bool PowersFail(Entity<WGHemophageComponent, BloodstreamComponent> ent)
    {
        return TotalBlood(ent) < ent.Comp2.BloodMaxVolume * ent.Comp1.PowerMinRatio;
    }

    /// <summary>Moves the hemophage between hunger stages, with their alert, speed and the host's pangs.</summary>
    private void UpdateHunger(Entity<WGHemophageComponent> ent, float ratio)
    {
        var (uid, comp) = ent;
        var stage = WGHemophageMath.Stage(ratio, comp.SatedRatio, comp.FedRatio, comp.HungryRatio);
        var now = _timing.CurTime;

        if (stage != comp.Hunger)
        {
            var wasStarving = comp.Hunger == WGHemophageHunger.Starving;
            var worse = stage > comp.Hunger;
            comp.Hunger = stage;
            Dirty(uid, comp);

            if (wasStarving != (stage == WGHemophageHunger.Starving))
                Movement.RefreshMovementSpeedModifiers(uid);

            // A stage that brings pangs announces itself at once.
            if (worse)
                comp.NextHungerMessage = now;
        }

        _alerts.ShowAlert(uid, stage switch
        {
            WGHemophageHunger.Sated => comp.SatedAlert,
            WGHemophageHunger.Fed => comp.FedAlert,
            WGHemophageHunger.Hungry => comp.HungryAlert,
            _ => comp.StarvingAlert,
        });

        if (stage < WGHemophageHunger.Hungry || now < comp.NextHungerMessage)
            return;

        comp.NextHungerMessage = now + comp.HungerMessageInterval;
        var key = stage == WGHemophageHunger.Starving ? "wg-hemophage-starving-pang" : "wg-hemophage-hungry-pang";
        _popup.PopupEntity(Loc.GetString(key), uid, uid, PopupType.MediumCaution);
    }

    /// <summary>Master of the House only keeps a starving host from going under: blood comes back up to a full bloodstream.</summary>
    private void TickMaster(Entity<WGHemophageComponent, BloodstreamComponent> ent, float seconds)
    {
        var (_, comp, blood) = ent;
        if (!comp.MasterOfTheHouse)
            return;

        var ceiling = blood.BloodMaxVolume * comp.HungryRatio;
        var total = TotalBlood(ent);
        if (total >= ceiling)
            return;

        AddBlood(ent, FixedPoint2.Min(blood.BloodMaxVolume * comp.MasterRegenPerSecond * seconds, ceiling - total), ceiling);
    }

    /// <summary>The satiated, dormant, nausea and blood meal alerts, matched to the hemophage's state.</summary>
    private void UpdateStatusAlerts(Entity<WGHemophageComponent> ent)
    {
        var (uid, comp) = ent;
        if (comp.Nausea >= comp.NauseaAlertLevel)
            _alerts.ShowAlert(uid, comp.NauseaAlert);
        else
            _alerts.ClearAlert(uid, comp.NauseaAlert);

        if (_meals.TryGetActive(uid, out _, out _, out _))
            _alerts.ShowAlert(uid, comp.MealAlert);
        else
            _alerts.ClearAlert(uid, comp.MealAlert);
    }

    #endregion

    #region Blood

    /// <summary>Bloodstream and reserve together.</summary>
    public FixedPoint2 TotalBlood(Entity<WGHemophageComponent, BloodstreamComponent> ent)
    {
        return StreamVolume(ent.Owner, ent.Comp2) + ent.Comp1.Reserve;
    }

    /// <summary>The most blood this hemophage can hold.</summary>
    public FixedPoint2 MaxBlood(Entity<WGHemophageComponent, BloodstreamComponent> ent)
    {
        return ent.Comp2.BloodMaxVolume * ent.Comp1.MaxRatio;
    }

    /// <summary>The blood held past a full bloodstream, in units; null for anyone but a hemophage.</summary>
    public FixedPoint2? GetReserve(EntityUid uid)
    {
        if (!TryComp<WGHemophageComponent>(uid, out var comp))
            return null;

        return comp.Reserve;
    }

    private FixedPoint2 StreamVolume(EntityUid uid, BloodstreamComponent blood)
    {
        return _solution.TryGetSolution(uid, blood.BloodSolutionName, out _, out var solution)
            ? solution.Volume
            : FixedPoint2.Zero;
    }

    /// <summary>
    /// Adds blood as it is, up to <paramref name="cap"/> in total, filling the bloodstream before the reserve. Feeding
    /// goes through <see cref="Intake"/> instead, which applies the blood's meal.
    /// </summary>
    /// <returns>The blood actually added.</returns>
    public FixedPoint2 AddBlood(Entity<WGHemophageComponent, BloodstreamComponent> ent, FixedPoint2 amount, FixedPoint2? cap = null)
    {
        var (uid, comp, blood) = ent;
        var limit = FixedPoint2.Min(cap ?? MaxBlood(ent), MaxBlood(ent));
        amount = FixedPoint2.Min(amount, limit - TotalBlood(ent));
        if (amount <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var room = blood.BloodMaxVolume - StreamVolume(uid, blood);
        var toStream = FixedPoint2.Max(FixedPoint2.Zero, FixedPoint2.Min(amount, room));
        var toReserve = amount - toStream;
        if (toStream > FixedPoint2.Zero && !_bloodstream.TryModifyBloodLevel(uid, toStream, blood))
            toStream = FixedPoint2.Zero;

        comp.Reserve += toReserve;
        return toStream + toReserve;
    }

    /// <summary>Takes blood out without spilling it, emptying the reserve before the bloodstream.</summary>
    public void RemoveBlood(Entity<WGHemophageComponent, BloodstreamComponent> ent, FixedPoint2 amount)
    {
        var (uid, comp, blood) = ent;
        if (amount <= FixedPoint2.Zero)
            return;

        var fromReserve = FixedPoint2.Min(amount, comp.Reserve);
        comp.Reserve -= fromReserve;
        amount -= fromReserve;
        if (amount <= FixedPoint2.Zero)
            return;

        if (_solution.TryGetSolution(uid, blood.BloodSolutionName, out var stream, out _))
            _solution.SplitSolution(stream.Value, amount);
    }

    /// <summary>Takes blood out of any body without spilling it. A hemophage loses its reserve first.</summary>
    public FixedPoint2 TakeBlood(EntityUid uid, BloodstreamComponent blood, FixedPoint2 amount)
    {
        if (TryComp<WGHemophageComponent>(uid, out var hemophage))
        {
            var ent = (uid, hemophage, blood);
            amount = FixedPoint2.Min(amount, TotalBlood(ent));
            RemoveBlood(ent, amount);
            return amount;
        }

        if (!_solution.TryGetSolution(uid, blood.BloodSolutionName, out var stream, out var solution))
            return FixedPoint2.Zero;

        amount = FixedPoint2.Min(amount, solution.Volume);
        _solution.SplitSolution(stream.Value, amount);
        return amount;
    }

    /// <summary>Room left for blood in a hemophage's pool, reserve included; null for anyone else.</summary>
    public FixedPoint2? BloodRoom(EntityUid uid)
    {
        if (!TryComp<WGHemophageComponent>(uid, out var hemophage) || !TryComp<BloodstreamComponent>(uid, out var blood))
            return null;

        var full = (uid, hemophage, blood);
        return FixedPoint2.Max(FixedPoint2.Zero, MaxBlood(full) - TotalBlood(full));
    }

    /// <summary>
    /// Units of a given <paramref name="reagent"/> a hemophage can still take before its pool is full, its meal's fill
    /// outside a living donor allowed for; null for anyone else.
    /// </summary>
    public FixedPoint2? InfusionRoom(EntityUid uid, string reagent = DonorBlood)
    {
        if (BloodRoom(uid) is not { } room || !TryComp<WGHemophageComponent>(uid, out var hemophage))
            return null;

        var fill = FillShare(hemophage, _meals.GetMeal(reagent), WGBloodIntake.Infused, 1f);
        return fill > 0f ? room / fill : FixedPoint2.Zero;
    }

    /// <summary>
    /// Gives a hemophage <paramref name="amount"/> of <paramref name="reagent"/> by needle, pack or drip, by its meal as
    /// infused: red blood is thin and universal globin fills fully, and neither carries a boon. False for anyone else.
    /// </summary>
    public bool TryGiveBlood(EntityUid uid, FixedPoint2 amount, string reagent = DonorBlood)
    {
        if (amount <= FixedPoint2.Zero || !HasComp<WGHemophageComponent>(uid))
            return false;

        Intake(uid, _meals.GetMeal(reagent), amount, WGBloodIntake.Infused);
        return true;
    }

    /// <summary>Any body's blood, a hemophage's reserve included.</summary>
    public FixedPoint2 BloodOf(EntityUid uid, BloodstreamComponent blood)
    {
        return TryComp<WGHemophageComponent>(uid, out var hemophage)
            ? TotalBlood((uid, hemophage, blood))
            : StreamVolume(uid, blood);
    }

    /// <summary>Moves reserve into the bloodstream as it drains, so the two read as one pool.</summary>
    private void TopUp(Entity<WGHemophageComponent, BloodstreamComponent> ent)
    {
        var (uid, comp, blood) = ent;
        if (comp.Reserve <= FixedPoint2.Zero)
            return;

        var room = blood.BloodMaxVolume - StreamVolume(uid, blood);
        var moved = FixedPoint2.Min(room, comp.Reserve);
        if (moved <= FixedPoint2.Zero)
            return;

        if (_bloodstream.TryModifyBloodLevel(uid, moved, blood))
            comp.Reserve -= moved;
    }

    private void UpdateBloodAlert(Entity<WGHemophageComponent, BloodstreamComponent> ent)
    {
        var comp = ent.Comp1;
        // A copy first: calling a method on the bloodstream's own field is an access the component forbids.
        var bloodMax = ent.Comp2.BloodMaxVolume;
        var normal = bloodMax.Float();
        var ratio = normal > 0f ? TotalBlood(ent).Float() / normal : 0f;
        var severity = WGHemophageMath.GaugeSeverity(ratio, comp.DeathRatio, comp.HungryRatio, comp.FedRatio,
            comp.SatedRatio, comp.MaxRatio);
        _alerts.ShowAlert(ent.Owner, comp.BloodAlert, severity);
    }

    private void OnBloodAlertClicked(Entity<WGHemophageComponent> ent, ref WGHemophageBloodAlertEvent args)
    {
        if (args.Handled || !TryComp<BloodstreamComponent>(ent, out var blood))
            return;

        args.Handled = true;
        var full = (ent.Owner, ent.Comp, blood);
        _popup.PopupEntity(Loc.GetString("wg-hemophage-blood-level",
                ("current", (int) TotalBlood(full).Float()),
                ("max", (int) MaxBlood(full).Float()),
                ("reserve", (int) ent.Comp.Reserve.Float())),
            ent, ent);
    }

    private void OnMealAlertClicked(Entity<WGHemophageComponent> ent, ref WGHemophageMealAlertEvent args)
    {
        if (args.Handled || !_meals.TryGetActive(ent, out var meal, out var boonLeft, out var costLeft) || meal == null)
            return;

        args.Handled = true;
        var lines = new List<string>();
        if (boonLeft > TimeSpan.Zero && meal.BoonName is { } boon)
        {
            lines.Add(Loc.GetString("wg-hemophage-meal-boon",
                ("name", Loc.GetString(boon)), ("minutes", Minutes(boonLeft))));
        }

        if (costLeft > TimeSpan.Zero && meal.CostName is { } cost)
        {
            var key = _meals.IsCostRunning(ent) ? "wg-hemophage-meal-cost" : "wg-hemophage-meal-cost-later";
            lines.Add(Loc.GetString(key, ("name", Loc.GetString(cost)), ("minutes", Minutes(costLeft))));
        }

        if (lines.Count > 0)
            _popup.PopupEntity(string.Join(" ", lines), ent, ent);
    }

    private static int Minutes(TimeSpan time) => Math.Max(1, (int) Math.Ceiling(time.TotalMinutes));

    #endregion

    private void OnMailGoodies(Entity<WGHemophageComponent> ent, ref WGMailGoodiesEvent args)
    {
        foreach (var (parcel, weight) in ent.Comp.MailGoodies)
            args.Parcels.TryAdd(parcel, weight);
    }

    #region Lifecycle

    private void OnTumorBuilt(Entity<WGHemophageTumorComponent> ent, ref InnateOrganBuiltEvent args)
    {
        ent.Comp.Native = true;
        ent.Comp.Masquerade = args.Pick.Settings.GetValueOrDefault(ent.Comp.Setting) == "Masquerade";
    }

    /// <summary>A body built with a tumor has lived with it, and shows that a tick later, once it has all its organs.</summary>
    private void UpdateNatives()
    {
        var query = EntityQueryEnumerator<WGHemophageComponent, BodyComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var comp, out var body, out var blood))
        {
            if (!comp.Unsettled)
                continue;

            comp.Unsettled = false;
            Settle((uid, comp, blood), body);
        }
    }

    /// <summary>Corrupts the organs around a tumor the body was built with, and starts it on its first meal.</summary>
    private void Settle(Entity<WGHemophageComponent, BloodstreamComponent> ent, BodyComponent body)
    {
        var uid = ent.Owner;
        foreach (var tumor in _body.GetBodyOrganEntityComps<WGHemophageTumorComponent>((uid, body)))
        {
            KeepMetabolism(tumor.Owner, tumor.Comp2.SlotId, body);
            if (!_body.GetBodyOrgans(uid, body).Any(organ => organ.Component.SlotId == WGTumorCorruptionSystem.TongueSlot))
                InsertTongue(uid, tumor.Comp1, body);

            foreach (var organ in _body.GetBodyOrgans(uid, body).ToList())
            {
                if (organ.Id != tumor.Owner && tumor.Comp1.CorruptSlots.Contains(organ.Component.SlotId))
                    _corruption.Corrupt(organ.Id, instant: true);
            }
        }

        ent.Comp1.Reserve = FixedPoint2.Zero;
        AddBlood(ent, ent.Comp2.BloodMaxVolume * ent.Comp1.StartRatio - TotalBlood(ent));
        UpdateBloodAlert(ent);

        if (TryComp<ActorComponent>(uid, out var actor))
            _chat.DispatchServerMessage(actor.PlayerSession, Loc.GetString("wg-hemophage-spawn-text"));
    }

    /// <summary>Has the tumor metabolise as the heart it replaced did, whatever the species.</summary>
    private void KeepMetabolism(EntityUid tumor, string slot, BodyComponent body)
    {
        if (_innate.Native(body, slot) is not { } heart
            || !_proto.Index<EntityPrototype>(heart).TryComp<MetabolizerComponent>(out var old, Factory)
            || old.MetabolizerTypes is not { } types
            || CompOrNull<MetabolizerComponent>(tumor)?.MetabolizerTypes is not { } tumorTypes)
            return;

        tumorTypes.Clear();
        tumorTypes.UnionWith(types);
    }

    /// <summary>Gives the head the tongue Meridian's hemophages drink with; Wolfgate bodies grow none of their own.</summary>
    private void InsertTongue(EntityUid uid, WGHemophageTumorComponent tumor, BodyComponent body)
    {
        if (_body.GetBodyChildrenOfType(uid, BodyPartType.Head, body).FirstOrDefault() is not { Id.Valid: true } head
            || !_body.TryCreateOrganSlot(head.Id, WGTumorCorruptionSystem.TongueSlot, out _, head.Component))
            return;

        Dirty(head.Id, head.Component); // creating the slot doesn't, and clients would lose the tongue
        var tongue = SpawnAttachedTo(tumor.Tongue, Transform(uid).Coordinates);
        if (!_body.InsertOrgan(head.Id, tongue, WGTumorCorruptionSystem.TongueSlot, head.Component))
            Del(tongue);
    }

    private void OnTumorAdded(Entity<WGHemophageTumorComponent> ent, ref OrganAddedToBodyEvent args)
    {
        var comp = EnsureComp<WGHemophageComponent>(args.Body);
        comp.Masquerade = ent.Comp.Masquerade;
        comp.Unsettled |= ent.Comp.Native;
        ent.Comp.Native = false;
    }

    private void OnTumorRemoved(Entity<WGHemophageTumorComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (!TerminatingOrDeleted(args.OldBody))
            RemCompDeferred<WGHemophageComponent>(args.OldBody);
    }

    /// <summary>A tumor deleted because its owner's picks changed: the body is healthy again.</summary>
    private void OnTumorWorking(Entity<WGHemophageTumorComponent> ent, ref InnateOrganWorkingEvent args)
    {
        if (args.Working || !TerminatingOrDeleted(ent) || TerminatingOrDeleted(args.Body))
            return;

        RemComp<WGHemophageComponent>(args.Body);
        _corruption.Cure(args.Body);
    }

    private void OnStartup(Entity<WGHemophageComponent> ent, ref ComponentStartup args)
    {
        var uid = ent.Owner;
        var comp = ent.Comp;

        comp.HadBreathingImmunity = HasComp<BreathingImmunityComponent>(uid);
        EnsureComp<BreathingImmunityComponent>(uid);
        comp.RemovedHunger = RemComp<HungerComponent>(uid);
        comp.RemovedThirst = RemComp<ThirstComponent>(uid);

        _actions.AddAction(uid, ref comp.DormantAction, comp.DormantActionId);
        _actions.AddAction(uid, ref comp.RegenAction, comp.RegenActionId);
        _actions.AddAction(uid, ref comp.ClotAction, comp.ClotActionId);
        _actions.AddAction(uid, ref comp.MasterAction, comp.MasterActionId);

        _activity.Track(uid);
        comp.NextUpdate = _timing.CurTime + UpdateInterval;
    }

    private void OnShutdown(Entity<WGHemophageComponent> ent, ref ComponentShutdown args)
    {
        var uid = ent.Owner;
        var comp = ent.Comp;
        if (TerminatingOrDeleted(uid))
            return;

        // Cleared first: the hunger stage alerts share the hunger alerts' category, which restored hunger then takes.
        foreach (var alert in new[]
                 {
                     comp.BloodAlert, comp.SatedAlert, comp.FedAlert, comp.HungryAlert, comp.StarvingAlert,
                     comp.SatiatedAlert, comp.DormantAlert, comp.NauseaAlert, comp.MealAlert, comp.RegenAlert,
                     comp.MasterAlert, comp.SlaveAlert,
                 })
        {
            _alerts.ClearAlert(uid, alert);
        }

        RemoveBreathingImmunity(ent);
        if (comp.RemovedHunger)
            RestoreFromPrototype<HungerComponent>(uid);
        if (comp.RemovedThirst)
            RestoreFromPrototype<ThirstComponent>(uid);

        RestoreStamina(ent);

        _actions.RemoveAction(uid, comp.DormantAction);
        _actions.RemoveAction(uid, comp.RegenAction);
        _actions.RemoveAction(uid, comp.ClotAction);
        _actions.RemoveAction(uid, comp.MasterAction);

        comp.Dormant = false;
        comp.MasterOfTheHouse = false;
        comp.Hunger = WGHemophageHunger.Fed;
        Movement.RefreshMovementSpeedModifiers(uid);
    }

    /// <summary>Takes away the tumor's breathing immunity, unless the body had its own.</summary>
    private void RemoveBreathingImmunity(Entity<WGHemophageComponent> ent)
    {
        if (!ent.Comp.HadBreathingImmunity)
            RemComp<BreathingImmunityComponent>(ent);
    }

    /// <summary>Puts back a component the tumor took away, as the body's own prototype defines it.</summary>
    private void RestoreFromPrototype<T>(EntityUid uid) where T : IComponent, new()
    {
        if (HasComp<T>(uid))
            return;

        var name = Factory.GetComponentName<T>();
        if (MetaData(uid).EntityPrototype is { } proto && proto.Components.TryGetValue(name, out var entry))
        {
            EntityManager.AddComponents(uid, new ComponentRegistry { [name] = entry }, false);
            return;
        }

        AddComp<T>(uid);
    }

    #endregion
}
