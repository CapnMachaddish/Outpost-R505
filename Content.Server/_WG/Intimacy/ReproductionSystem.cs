using System.Linq;
using System.Numerics;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Sprite;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>Round-local pregnancy. Conception preferences belong to the profile, current stages to the body.</summary>
public sealed partial class ReproductionSystem : EntitySystem
{
    [Dependency] private BodyRigShapeSystem _shape = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private SharedGenitalsSystem _genitals = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private FoodSystem _food = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedScaleVisualsSystem _scale = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGReproduction";
    private static readonly ProtoId<ConsentTogglePrototype> Share = "WGSharePregnancy";
    private static readonly ProtoId<ConsentTogglePrototype> Symptoms = "WGPregnancySymptoms";
    private static readonly ProtoId<ConsentTogglePrototype> Carry = "WGEggCarrying";

    /// <summary>Far enough that the body doesn't draw over the egg.</summary>
    private const float EggDistance = 0.7f;

    /// <summary>How many medium eggs fill an average body. A larger or smaller one holds as many as its bulk allows.</summary>
    private const float Room = 6f;

    /// <summary>The share of its room from which a body is at each level of fullness.</summary>
    private static readonly float[] FullnessAt = { 0.6f, 1f, 1.75f };

    /// <summary>How many different notices there are for each level of fullness.</summary>
    private const int FullnessLines = 3;

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyClimaxEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyReproductionEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyOvipositionEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPregnancyEffects, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPregnancyVisuals, OnSwitch);
    }

    private void OnSwitch(bool value)
    {
        var query = AllEntityQuery<PrivatePregnancyComponent>();
        var bodies = new List<EntityUid>();
        while (query.MoveNext(out var uid, out _))
            bodies.Add(uid);

        foreach (var uid in bodies)
        {
            if (!WolfgateCVars.AllowsReproduction(_cfg))
                Clear(uid);
            else if (TryComp<PrivatePregnancyComponent>(uid, out var pregnancy))
                Refresh(uid, pregnancy);
        }
    }

    private bool OptedIn(EntityUid body)
    {
        return WolfgateCVars.AllowsReproduction(_cfg) && _genitals.IsAdult(body) && _consent.HasMaster(body)
            && _consent.HasStrictConsent(body, IntimacySystem.Toggle) && _consent.HasStrictConsent(body, Toggle);
    }

    private bool CanCarry(EntityUid body)
    {
        return OptedIn(body) && TryComp<GenitalsComponent>(body, out var anatomy)
            && anatomy.Womb && (anatomy.Lost & GenitalSlotFlags.Womb) == 0;
    }

    /// <summary>Every route requires a womb and both profiles' fertility. The recipient's profile limits eligible routes.</summary>
    public ConceptionRoute AvailableRoutes(EntityUid source, EntityUid recipient)
    {
        if (source == recipient || !OptedIn(source) || !CanCarry(recipient)
            || HasComp<PrivatePregnancyComponent>(recipient)
            || !TryComp<GenitalsComponent>(source, out var donor) || donor.SourceProfile?.Fertile != true
            || !donor.HasExternalOrgan(GenitalSlot.Penis) || donor.Testicles == null
            || (donor.Lost & GenitalSlotFlags.Testicles) != 0)
            return ConceptionRoute.None;

        var anatomy = Comp<GenitalsComponent>(recipient);
        if (anatomy.SourceProfile is not { Fertile: true, PregnancyChance: > 0 and <= 100 } profile
            || profile.LayEggs && !_cfg.GetCVar(WolfgateCVars.IntimacyOvipositionEnabled))
            return ConceptionRoute.None;

        var routes = profile.Routes & ConceptionRoute.All;
        if (!anatomy.HasExternalOrgan(GenitalSlot.Vagina))
            routes &= ~ConceptionRoute.Vaginal;
        if ((routes & ConceptionRoute.Oral) != 0 && _food.IsMouthBlocked(recipient))
            routes &= ~ConceptionRoute.Oral;

        return routes;
    }

    /// <summary>Whether a pregnancy attempt is possible in the current interaction.</summary>
    public bool CanConceive(EntityUid source, EntityUid recipient)
    {
        return AvailableRoutes(source, recipient) != ConceptionRoute.None;
    }

    /// <summary>Accept exactly one currently eligible route.</summary>
    public bool AllowsRoute(EntityUid source, EntityUid recipient, ConceptionRoute route)
    {
        return (route is ConceptionRoute.Vaginal or ConceptionRoute.Anal or ConceptionRoute.Oral)
            && (AvailableRoutes(source, recipient) & route) != 0;
    }

    /// <summary>The clutch this character conceives, or none if they don't lay eggs.</summary>
    internal EggPlan Plan(EntityUid recipient)
    {
        if (!_cfg.GetCVar(WolfgateCVars.IntimacyOvipositionEnabled)
            || Comp<GenitalsComponent>(recipient).SourceProfile?.LayEggs != true)
            return default;

        return Clutch(recipient);
    }

    /// <summary>A clutch as the player whose eggs they are set it up, drawn from their range.</summary>
    private EggPlan Clutch(EntityUid layer)
    {
        var profile = CompOrNull<GenitalsComponent>(layer)?.SourceProfile ?? GenitalProfile.Empty;
        var most = Math.Clamp(_cfg.GetCVar(WolfgateCVars.IntimacyEggMax), 1, GenitalProfile.MostEggs);
        var count = _random.Next(Math.Min(profile.EggsFrom, most), Math.Min(profile.EggsTo, most) + 1);
        return new EggPlan(count,
            Math.Clamp(_cfg.GetCVar(WolfgateCVars.IntimacyEggDelayMinutes), 1, 1440),
            Math.Clamp(_cfg.GetCVar(WolfgateCVars.IntimacyEggIntervalSeconds), 1, 3600), profile.EggSize, profile.EggColor);
    }

    /// <summary>Roll once after rechecking the selected route.</summary>
    internal bool Conceive(EntityUid source, EntityUid recipient, ConceptionRoute route)
    {
        if (!AllowsRoute(source, recipient, route) || !TryComp<ActorComponent>(recipient, out var actor)
            || _random.Next(100) >= Comp<GenitalsComponent>(recipient).SourceProfile!.PregnancyChance)
            return false;

        Begin(recipient, actor, Plan(recipient), false);
        return true;
    }

    /// <summary>Whether a body holds eggs from an ovipositor. It needs no womb or fertility, only this opt-in of its player.</summary>
    private bool CanHoldClutch(EntityUid body)
    {
        return _cfg.GetCVar(WolfgateCVars.IntimacyOvipositionEnabled) && OptedIn(body) && _consent.HasStrictConsent(body, Carry);
    }

    /// <summary>Whether an ovipositor may leave a clutch in a body, or go on with the one it is laying.</summary>
    internal bool CanImplant(EntityUid source, EntityUid recipient)
    {
        return source != recipient && OptedIn(source) && CanHoldClutch(recipient)
            && (!TryComp<PrivatePregnancyComponent>(recipient, out var clutch) || clutch.Filling == source);
    }

    /// <summary>What keeps a player from laying eggs in anybody that is up to them or the server, or null.</summary>
    internal string? LayProblem(EntityUid source)
    {
        if (!WolfgateCVars.AllowsReproduction(_cfg) || !_cfg.GetCVar(WolfgateCVars.IntimacyOvipositionEnabled))
            return "wg-intimacy-lay-problem-server";

        return OptedIn(source) ? null : "wg-intimacy-lay-problem-consent";
    }

    /// <summary>Leaves a whole clutch at once, without a roll: both players chose it.</summary>
    internal bool Implant(EntityUid source, EntityUid recipient)
    {
        if (!CanImplant(source, recipient) || !TryComp<ActorComponent>(recipient, out var actor))
            return false;

        Begin(recipient, actor, Clutch(source), true);
        Comp<PrivatePregnancyComponent>(recipient).LaidBy = source;
        return true;
    }

    /// <summary>How many eggs the next clutch of a body has.</summary>
    internal int ClutchSize(EntityUid layer) => Clutch(layer).Count;

    /// <summary>Lays some eggs of a clutch that <see cref="Seal"/> completes. None come out before that.</summary>
    /// <returns>How many are in there now, or zero if it isn't possible.</returns>
    internal int AddEggs(EntityUid source, EntityUid recipient, int count)
    {
        if (count <= 0 || !CanImplant(source, recipient) || !TryComp<ActorComponent>(recipient, out var actor))
            return 0;

        if (!TryComp<PrivatePregnancyComponent>(recipient, out var clutch))
        {
            Begin(recipient, actor, Clutch(source) with { Count = count }, true);
            clutch = Comp<PrivatePregnancyComponent>(recipient);
            clutch.LaidBy = clutch.Filling = source;
            return count;
        }

        clutch.Plan = clutch.Plan with { Count = clutch.Plan.Count + count };
        clutch.Remaining += count;
        Refresh(recipient, clutch);
        return clutch.Remaining;
    }

    /// <summary>Nothing more goes into the clutch in a body.</summary>
    internal void Seal(EntityUid body)
    {
        if (TryComp<PrivatePregnancyComponent>(body, out var clutch))
            clutch.Filling = null;
    }

    /// <summary>Whether a body has eggs to bring out that somebody may know of: their own, those they laid or shared ones.</summary>
    internal bool KnowsEggs(EntityUid viewer, EntityUid body)
    {
        return TryComp<PrivatePregnancyComponent>(body, out var clutch) && clutch.Remaining > 0 && clutch.Filling == null
            && Retain(body, clutch)
            && (viewer == body || clutch.LaidBy == viewer || _consent.HasStrictConsent(body, Share));
    }

    /// <summary>Brings one egg out ahead of its time.</summary>
    /// <returns>How many are left.</returns>
    internal int PushEgg(EntityUid body)
    {
        if (!TryComp<PrivatePregnancyComponent>(body, out var clutch) || clutch.Remaining == 0
            || !TryComp<ActorComponent>(body, out var actor))
            return 0;

        Drop(body, clutch, actor);
        if (clutch.Remaining == 0)
        {
            Clear(body);
            return 0;
        }

        Refresh(body, clutch);
        return clutch.Remaining;
    }

    private void Begin(EntityUid recipient, ActorComponent actor, EggPlan plan, bool implanted)
    {
        var pregnancy = EnsureComp<PrivatePregnancyComponent>(recipient);
        pregnancy.Implanted = implanted;
        pregnancy.Started = _time.CurTime;
        pregnancy.NextSymptom = _time.CurTime + TimeSpan.FromMinutes(2);
        pregnancy.Player = actor.PlayerSession.UserId;
        pregnancy.Plan = plan;
        pregnancy.Remaining = plan.Count;
        pregnancy.NextEgg = pregnancy.Started + TimeSpan.FromMinutes(plan.DelayMinutes);
        Refresh(recipient, pregnancy);
    }

    /// <summary>Clamp the stage length and stop progression at stage four.</summary>
    public static byte StageAt(TimeSpan elapsed, int minutes)
    {
        return (byte) Math.Clamp(1 + (int) (elapsed.TotalMinutes / Math.Clamp(minutes, 1, 1440)), 1, 4);
    }

    /// <summary>Current stage while the same player still consents.</summary>
    public int Stage(EntityUid body)
    {
        if (!TryComp<PrivatePregnancyComponent>(body, out var pregnancy) || !Retain(body, pregnancy))
            return 0;

        var elapsed = _time.CurTime - pregnancy.Started;
        if (pregnancy.Plan.Count == 0)
            return StageAt(elapsed, _cfg.GetCVar(WolfgateCVars.IntimacyPregnancyStageMinutes));

        // Spread the same four stages across incubation, then ease the effects as each egg leaves.
        var progress = elapsed.TotalMinutes / pregnancy.Plan.DelayMinutes;
        var developed = Math.Clamp(1 + (int) (progress * 4), 1, 4);
        return Math.Min(developed, (int) Math.Ceiling(4d * pregnancy.Remaining / pregnancy.Plan.Count));
    }

    private bool Retain(EntityUid body, PrivatePregnancyComponent pregnancy)
    {
        if (pregnancy.Implanted)
            return CanHoldClutch(body) && (!TryComp<ActorComponent>(body, out var carrier)
                || carrier.PlayerSession.UserId == pregnancy.Player);

        return CanCarry(body)
            && (pregnancy.Plan.Count == 0 || _cfg.GetCVar(WolfgateCVars.IntimacyOvipositionEnabled)
                && Comp<GenitalsComponent>(body).SourceProfile?.LayEggs == true)
            && (!TryComp<ActorComponent>(body, out var actor)
            || actor.PlayerSession.UserId == pregnancy.Player);
    }

    /// <summary>Expose progress only to the owner's interaction panel.</summary>
    internal void Describe(EntityUid body, IntimacyView view)
    {
        view.PregnancyStage = Stage(body);
        if (view.PregnancyStage == 0 || !TryComp<PrivatePregnancyComponent>(body, out var pregnancy)
            || pregnancy.Remaining == 0)
            return;

        view.EggsRemaining = pregnancy.Remaining;
        view.NextEggSeconds = Math.Max(0, (int) Math.Ceiling((pregnancy.NextEgg - _time.CurTime).TotalSeconds));
    }

    /// <summary>Lay at most one egg per tick. A returning player never receives an overdue batch at once.</summary>
    private bool FinishClutch(EntityUid body, PrivatePregnancyComponent pregnancy)
    {
        if (pregnancy.Remaining == 0 || pregnancy.Filling != null || _time.CurTime < pregnancy.NextEgg
            || !TryComp<ActorComponent>(body, out var actor) || !_consent.IsActivelyPresent(body)
            || !_mobs.IsAlive(body) || Transform(body).MapID == MapId.Nullspace)
            return false;

        Drop(body, pregnancy, actor);
        return pregnancy.Remaining == 0;
    }

    /// <summary>One egg comes out, and its carrier is told.</summary>
    private void Drop(EntityUid body, PrivatePregnancyComponent pregnancy, ActorComponent actor)
    {
        LayEgg(body, pregnancy.Plan);
        pregnancy.Remaining--;
        // Pushing one out early doesn't hurry the rest.
        var next = _time.CurTime + TimeSpan.FromSeconds(pregnancy.Plan.IntervalSeconds);
        if (next > pregnancy.NextEgg)
            pregnancy.NextEgg = next;

        var notice = pregnancy.Remaining == 0 ? Loc.GetString("wg-intimacy-egg-last")
            : Loc.GetString("wg-intimacy-egg-laid", ("count", pregnancy.Remaining));
        _popup.PopupEntity(notice, body, Filter.SinglePlayer(actor.PlayerSession), false, PopupType.Medium);
    }

    /// <summary>The egg prototype for a shell colour. White is the base egg.</summary>
    internal static EntProtoId EggPrototype(EggColor color) =>
        color == EggColor.White ? "WGInertEgg" : $"WGInertEgg{color}";

    /// <summary>Place the egg behind the body, or on another free side. Items draw under mobs, so one at its centre is hidden.</summary>
    private void LayEgg(EntityUid body, EggPlan plan)
    {
        var egg = SpawnNextToOrDrop(EggPrototype(plan.Color), body);
        if (plan.Size == EggSize.Small)
            _scale.SetSpriteScale(egg, new Vector2(0.7f));
        else if (plan.Size == EggSize.Large)
        {
            _scale.SetSpriteScale(egg, new Vector2(1.4f));
            _items.SetSize(egg, "Small");
        }

        if (_containers.IsEntityInContainer(egg))
            return;

        var origin = _transform.GetMapCoordinates(body);
        var behind = _transform.GetWorldRotation(body).Opposite();
        for (var side = 0; side < 4; side++)
        {
            var spot = origin.Offset((behind + Angle.FromDegrees(90 * side)).ToWorldVec() * EggDistance);
            if (!_interaction.InRangeUnobstructed(body, spot, EggDistance + 0.1f))
                continue;

            _transform.SetMapCoordinates(egg, spot);
            return;
        }
    }

    /// <summary>How full of eggs a body is, from 0 to 3, by how many are left, how big they are and how big it is.</summary>
    private byte Fullness(EntityUid body, PrivatePregnancyComponent pregnancy)
    {
        return FullnessOf(pregnancy.Remaining, pregnancy.Plan.Size, _shape.Metrics(body).Bulk);
    }

    internal static byte FullnessOf(int eggs, EggSize size, float bulk)
    {
        var volume = size switch
        {
            EggSize.Small => 0.5f,
            EggSize.Large => 2f,
            _ => 1f,
        };
        var share = eggs * volume / (Room * Math.Max(0.25f, bulk));
        return (byte) FullnessAt.Count(at => share >= at);
    }

    /// <summary>Only the examiner receives the result of an authorized scan.</summary>
    public void Scan(EntityUid user, EntityUid patient)
    {
        if (!_consent.CanExamine(user, patient) || user != patient && !_consent.HasStrictConsent(patient, Share)
            || !TryComp<ActorComponent>(user, out var actor))
            return;

        var stage = Stage(patient);
        if (stage != 0)
            _popup.PopupEntity(Loc.GetString("wg-intimacy-scan", ("stage", stage)), patient,
                Filter.SinglePlayer(actor.PlayerSession), false);
    }

    private void ShareStage(EntityUid body, byte stage)
    {
        if (!TryComp<GenitalsComponent>(body, out var anatomy) || anatomy.VisiblePregnancyStage == stage)
            return;

        anatomy.VisiblePregnancyStage = stage;
        DirtyField(body, anatomy, nameof(GenitalsComponent.VisiblePregnancyStage));
    }

    /// <summary>Remove both the private state and all derived effects.</summary>
    internal bool Clear(EntityUid body)
    {
        if (!RemComp<PrivatePregnancyComponent>(body))
            return false;

        ShareStage(body, 0);
        RemComp<PregnancyStageComponent>(body);
        RefreshRates(body);
        return true;
    }

    private void RefreshRates(EntityUid body)
    {
        _hunger.WgRefreshNeeds(body);
        _movement.RefreshMovementSpeedModifiers(body);
    }

    /// <summary>Refresh derived state only when a stage, visibility or gameplay switch changes.</summary>
    private void Refresh(EntityUid body, PrivatePregnancyComponent pregnancy)
    {
        var stage = (byte) Stage(body);
        if (stage == 0)
        {
            Clear(body);
            return;
        }

        var effects = _cfg.GetCVar(WolfgateCVars.IntimacyPregnancyEffects);
        var state = EnsureComp<PregnancyStageComponent>(body);
        var fullness = Fullness(body, pregnancy);
        if (state.Stage != stage || state.Effects != effects || state.Fullness != fullness)
        {
            // They chose to carry, so filling up is told even without the occasional notices.
            if (effects && fullness > state.Fullness && TryComp<ActorComponent>(body, out var carrier))
            {
                _popup.PopupEntity(Loc.GetString($"wg-intimacy-full-{fullness}"), body,
                    Filter.SinglePlayer(carrier.PlayerSession), false, PopupType.Medium);
            }

            state.Fullness = fullness;
            state.Stage = stage;
            state.Effects = effects;
            Dirty(body, state);
            RefreshRates(body);
        }

        ShareStage(body, _cfg.GetCVar(WolfgateCVars.IntimacyPregnancyVisuals) && _consent.HasStrictConsent(body, Share)
            ? stage : (byte) 0);

        if (!effects || _time.CurTime < pregnancy.NextSymptom || !_consent.HasStrictConsent(body, Symptoms)
            || !TryComp<ActorComponent>(body, out var actor))
            return;

        pregnancy.NextSymptom = _time.CurTime + TimeSpan.FromMinutes(_random.Next(3, 7));
        var key = fullness > 0 ? $"wg-intimacy-full-{fullness}-{_random.Next(FullnessLines)}"
            : pregnancy.Remaining > 0 ? "wg-intimacy-egg-symptom"
            : stage >= 3 && _random.Next(5) != 0 ? "wg-intimacy-movement" : "wg-intimacy-nausea";
        _popup.PopupEntity(Loc.GetString(key), body, Filter.SinglePlayer(actor.PlayerSession), false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _nextCheck)
            return;

        _nextCheck = _time.CurTime + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<PrivatePregnancyComponent>();
        while (query.MoveNext(out var uid, out var pregnancy))
        {
            if (!Retain(uid, pregnancy) || FinishClutch(uid, pregnancy))
                Clear(uid);
            else
                Refresh(uid, pregnancy);
        }
    }
}

/// <summary>Zero eggs denotes a regular pregnancy.</summary>
internal readonly record struct EggPlan(int Count, int DelayMinutes, int IntervalSeconds, EggSize Size, EggColor Color);

/// <summary>Server-only state belonging to one player on one body.</summary>
[RegisterComponent]
public sealed partial class PrivatePregnancyComponent : Component
{
    internal EggPlan Plan;
    internal int Remaining;

    /// <summary>Whether it is a clutch from an ovipositor, which goes by an opt-in of its own.</summary>
    internal bool Implanted;

    /// <summary>Whose ovipositor it came from, and who is still laying it.</summary>
    internal EntityUid? LaidBy;
    internal EntityUid? Filling;
    internal TimeSpan NextEgg;
    public TimeSpan Started;
    public TimeSpan NextSymptom;
    public Robust.Shared.Network.NetUserId Player;
}
