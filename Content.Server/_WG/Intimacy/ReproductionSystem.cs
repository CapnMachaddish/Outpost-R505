using Content.Server.Nutrition.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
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
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGReproduction";
    private static readonly ProtoId<ConsentTogglePrototype> Share = "WGSharePregnancy";
    private static readonly ProtoId<ConsentTogglePrototype> Symptoms = "WGPregnancySymptoms";

    /// <summary>Far enough that the body doesn't draw over the egg.</summary>
    private const float EggDistance = 0.7f;
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WolfgateCVars.NsfwEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.ClimaxEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.ReproductionEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.OvipositionEnabled, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.PregnancyEffects, OnSwitch);
        Subs.CVar(_cfg, WolfgateCVars.PregnancyVisuals, OnSwitch);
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
            || profile.LayEggs && !_cfg.GetCVar(WolfgateCVars.OvipositionEnabled))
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

    /// <summary>Read the configured timing and clutch size for this character.</summary>
    internal EggPlan Plan(EntityUid recipient)
    {
        if (!_cfg.GetCVar(WolfgateCVars.OvipositionEnabled)
            || Comp<GenitalsComponent>(recipient).SourceProfile?.LayEggs != true)
            return default;

        return new EggPlan(Math.Clamp(_cfg.GetCVar(WolfgateCVars.EggCount), 1, 12),
            Math.Clamp(_cfg.GetCVar(WolfgateCVars.EggDelayMinutes), 1, 1440),
            Math.Clamp(_cfg.GetCVar(WolfgateCVars.EggIntervalSeconds), 1, 3600));
    }

    /// <summary>Roll once after rechecking the selected route.</summary>
    internal bool Conceive(EntityUid source, EntityUid recipient, ConceptionRoute route)
    {
        if (!AllowsRoute(source, recipient, route) || !TryComp<ActorComponent>(recipient, out var actor)
            || _random.Next(100) >= Comp<GenitalsComponent>(recipient).SourceProfile!.PregnancyChance)
            return false;

        var pregnancy = EnsureComp<PrivatePregnancyComponent>(recipient);
        pregnancy.Started = _time.CurTime;
        pregnancy.NextSymptom = _time.CurTime + TimeSpan.FromMinutes(2);
        pregnancy.Player = actor.PlayerSession.UserId;
        pregnancy.Plan = Plan(recipient);
        pregnancy.Remaining = pregnancy.Plan.Count;
        pregnancy.NextEgg = pregnancy.Started + TimeSpan.FromMinutes(pregnancy.Plan.DelayMinutes);
        Refresh(recipient, pregnancy);
        return true;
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
            return StageAt(elapsed, _cfg.GetCVar(WolfgateCVars.PregnancyStageMinutes));

        // Spread the same four stages across incubation, then ease the effects as each egg leaves.
        var progress = elapsed.TotalMinutes / pregnancy.Plan.DelayMinutes;
        var developed = Math.Clamp(1 + (int) (progress * 4), 1, 4);
        return Math.Min(developed, (int) Math.Ceiling(4d * pregnancy.Remaining / pregnancy.Plan.Count));
    }

    private bool Retain(EntityUid body, PrivatePregnancyComponent pregnancy)
    {
        return CanCarry(body)
            && (pregnancy.Plan.Count == 0 || _cfg.GetCVar(WolfgateCVars.OvipositionEnabled)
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
        if (pregnancy.Remaining == 0 || _time.CurTime < pregnancy.NextEgg
            || !TryComp<ActorComponent>(body, out var actor) || !_consent.IsActivelyPresent(body)
            || !_mobs.IsAlive(body) || Transform(body).MapID == MapId.Nullspace)
            return false;

        LayEgg(body);
        pregnancy.Remaining--;
        pregnancy.NextEgg = _time.CurTime + TimeSpan.FromSeconds(pregnancy.Plan.IntervalSeconds);
        var notice = pregnancy.Remaining == 0 ? Loc.GetString("wg-intimacy-egg-last")
            : Loc.GetString("wg-intimacy-egg-laid", ("count", pregnancy.Remaining));
        _popup.PopupEntity(notice, body, Filter.SinglePlayer(actor.PlayerSession), false, PopupType.Medium);
        return pregnancy.Remaining == 0;
    }

    /// <summary>The egg prototype for a shell colour. White is the base egg.</summary>
    internal static EntProtoId EggPrototype(EggColor color) =>
        color == EggColor.White ? "WGInertEgg" : $"WGInertEgg{color}";

    /// <summary>Place the egg behind the body, or on another free side. Items draw under mobs, so one at its centre is hidden.</summary>
    private void LayEgg(EntityUid body)
    {
        var color = Comp<GenitalsComponent>(body).SourceProfile?.EggColor ?? EggColor.White;
        var egg = SpawnNextToOrDrop(EggPrototype(color), body);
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

        var effects = _cfg.GetCVar(WolfgateCVars.PregnancyEffects);
        var state = EnsureComp<PregnancyStageComponent>(body);
        if (state.Stage != stage || state.Effects != effects)
        {
            state.Stage = stage;
            state.Effects = effects;
            Dirty(body, state);
            RefreshRates(body);
        }

        ShareStage(body, _cfg.GetCVar(WolfgateCVars.PregnancyVisuals) && _consent.HasStrictConsent(body, Share)
            ? stage : (byte) 0);

        if (!effects || _time.CurTime < pregnancy.NextSymptom || !_consent.HasStrictConsent(body, Symptoms)
            || !TryComp<ActorComponent>(body, out var actor))
            return;

        pregnancy.NextSymptom = _time.CurTime + TimeSpan.FromMinutes(_random.Next(3, 7));
        var key = pregnancy.Remaining > 0 ? "wg-intimacy-egg-symptom"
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
internal readonly record struct EggPlan(int Count, int DelayMinutes, int IntervalSeconds);

/// <summary>Server-only state belonging to one player on one body.</summary>
[RegisterComponent]
public sealed partial class PrivatePregnancyComponent : Component
{
    internal EggPlan Plan;
    internal int Remaining;
    internal TimeSpan NextEgg;
    public TimeSpan Started;
    public TimeSpan NextSymptom;
    public Robust.Shared.Network.NetUserId Player;
}
