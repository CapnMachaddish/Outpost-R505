using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Chemistry.Components;
using Content.Server.Chemistry.EntitySystems;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Server._WG.RaceReptilian;
using Content.Server._WG.Synthetics;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Synthetics;
using Content.Shared.Actions;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>
/// Glands that strike: the action readies one for a few seconds, and the next unarmed hit in that time injects what it
/// holds. In the torso it poisons whoever hits the body unarmed instead. Each fills up again on food, or on charge.
/// </summary>
public sealed partial class StrikeGlandSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private FoodSystem _food = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SolutionInjectOnCollideSystem _injector = default!;
    [Dependency] private WGChassisPanelSystem _chassis = default!;
    [Dependency] private WingedFlightSystem _wings = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStrikeGlandComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGStrikeGlandComponent, InnateOrganBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGStrikeGlandComponent, InnateOrganWorkingEvent>(OnWorking);
        SubscribeLocalEvent<WGStrikeGlandComponent, WGReadyStrikeActionEvent>(OnReady);
        SubscribeLocalEvent<WGStrikerComponent, MeleeHitEvent>(OnHit);
        SubscribeLocalEvent<WGStrikerComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<WGStrikerComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGStrikeGlandComponent, WGInnateOrganComponent>();
        while (query.MoveNext(out var uid, out var gland, out var organ))
        {
            if (gland.NextRefill > now)
                continue;

            gland.NextRefill = now + gland.RefillInterval;
            if (organ.WorksIn is { } body && !_mobs.IsDead(body))
                Refill((uid, gland), body);
        }
    }

    private void OnMapInit(Entity<WGStrikeGlandComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextRefill = _timing.CurTime + ent.Comp.RefillInterval;
        Fill(ent);
    }

    private void OnBuilt(Entity<WGStrikeGlandComponent> ent, ref InnateOrganBuiltEvent args)
    {
        if (!args.Pick.Settings.TryGetValue(ent.Comp.Solution, out var reagent))
            return;

        ent.Comp.Reagent = reagent;
        Fill(ent);
    }

    /// <summary>Fills it to the brim with what it makes, and nothing else.</summary>
    private void Fill(Entity<WGStrikeGlandComponent> ent)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var solution, out var contents))
            return;

        _solutions.RemoveAllSolution(solution.Value);
        _solutions.TryAddReagent(solution.Value, ent.Comp.Reagent, contents.MaxVolume, out _);
    }

    private void Refill(Entity<WGStrikeGlandComponent> ent, EntityUid body)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var solution, out var contents)
            || contents.AvailableVolume <= 0)
            return;

        if (TryComp<HungerComponent>(body, out var hunger))
        {
            if (_hunger.IsHungerBelowState(body, HungerThreshold.Okay, comp: hunger))
                return;

            _hunger.ModifyHunger(body, -ent.Comp.RefillHunger, hunger);
        }
        else if (HasComp<WGChassisComponent>(body)
                 && (!_chassis.TryGetCell(body, out var cell) || !_battery.TryUseCharge(cell.Value, ent.Comp.RefillCharge, cell.Value.Comp)))
        {
            return;
        }

        _solutions.TryAddReagent(solution.Value, ent.Comp.Reagent, ent.Comp.RefillAmount, out _);
    }

    private void OnWorking(Entity<WGStrikeGlandComponent> ent, ref InnateOrganWorkingEvent args)
    {
        ent.Comp.ReadyUntil = null;
        if (args.Working)
        {
            EnsureComp<WGStrikerComponent>(args.Body).Glands.Add(ent);
            _actions.AddAction(args.Body, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
            return;
        }

        QueueDel(ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
        if (TryComp<WGStrikerComponent>(args.Body, out var striker) && striker.Glands.Remove(ent) && striker.Glands.Count == 0)
            RemCompDeferred(args.Body, striker);
    }

    private void OnReady(Entity<WGStrikeGlandComponent> ent, ref WGReadyStrikeActionEvent args)
    {
        if (args.Handled)
            return;

        var body = args.Performer;
        var strike = Strike(ent, body);
        var name = strike.ToString().ToLowerInvariant();
        if (IsBlocked(body, strike))
        {
            _popup.PopupEntity(Loc.GetString($"wg-strike-blocked-{name}"), body, body, PopupType.SmallCaution);
            return;
        }

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var contents) || contents.Volume <= 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-strike-empty"), body, body, PopupType.SmallCaution);
            return;
        }

        args.Handled = true;
        ent.Comp.ReadyUntil = _timing.CurTime + ent.Comp.ReadyTime;
        _popup.PopupEntity(Loc.GetString($"wg-strike-ready-{name}", ("user", body)), body, PopupType.MediumCaution);
        _audio.PlayPvs(ent.Comp.ReadySound, body);
    }

    private void OnHit(Entity<WGStrikerComponent> ent, ref MeleeHitEvent args)
    {
        // Raised on the weapon, which the body itself is in an unarmed attack.
        if (!args.IsHit || args.User != ent.Owner)
            return;

        foreach (var target in args.HitEntities)
        {
            if (target != ent.Owner && HasComp<BloodstreamComponent>(target))
            {
                StrikeWith(ent, target, skin: false);
                return;
            }
        }
    }

    private void OnAttacked(Entity<WGStrikerComponent> ent, ref AttackedEvent args)
    {
        if (args.Used == args.User && args.User != ent.Owner && HasComp<BloodstreamComponent>(args.User))
            StrikeWith(ent, args.User, skin: true);
    }

    /// <summary>Injects a target with the first readied gland that gets through to it. The others stay ready.</summary>
    private void StrikeWith(Entity<WGStrikerComponent> body, EntityUid target, bool skin)
    {
        foreach (var uid in body.Comp.Glands)
        {
            if (!TryComp<WGStrikeGlandComponent>(uid, out var gland)
                || gland.ReadyUntil is not { } until
                || until < _timing.CurTime
                || !TryComp<MeleeChemicalInjectorComponent>(uid, out var injector))
                continue;

            var strike = Strike(uid, body);
            if (strike == WGStrike.Skin != skin
                || IsBlocked(body, strike)
                || !_injector.WgTryStrike((uid, injector), target, body))
                continue;

            gland.ReadyUntil = null;
            _audio.PlayPvs(gland.StrikeSound, target);
            var name = strike.ToString().ToLowerInvariant();
            _popup.PopupEntity(Loc.GetString($"wg-strike-hit-{name}", ("user", body.Owner), ("target", target)), target, PopupType.MediumCaution);
            return;
        }
    }

    /// <summary>How a gland strikes from the part it is in.</summary>
    public WGStrike Strike(EntityUid gland, EntityUid body)
    {
        var part = CompOrNull<BodyPartComponent>(Transform(gland).ParentUid)?.PartType ?? BodyPartType.Torso;
        return InnateOrganRules.StrikeOf(part, part == BodyPartType.Torso && HasDrawnTail(body));
    }

    private bool HasDrawnTail(EntityUid body)
    {
        return !HasComp<WGTailGoneComponent>(body)
               && TryComp<HumanoidAppearanceComponent>(body, out var humanoid)
               && humanoid.BodyRig == null
               && InnateOrganRules.HasTail(humanoid.MarkingSet.Markings.Values.SelectMany(list => list).Select(marking => marking.MarkingId), _proto);
    }

    /// <summary>Whether what the body wears is in the way of a strike.</summary>
    public bool IsBlocked(EntityUid body, WGStrike strike) => strike switch
    {
        WGStrike.Bite => _food.IsMouthBlocked(body),
        WGStrike.Claw => _inventory.TryGetSlotEntity(body, "gloves", out _),
        WGStrike.Kick => _inventory.TryGetSlotEntity(body, "shoes", out _),
        WGStrike.Sting => _wings.InHardsuit(body),
        _ => _inventory.TryGetSlotEntity(body, "outerClothing", out _),
    };

    /// <summary>What a strike comes with can be seen, unless something is worn over it.</summary>
    private void OnExamined(Entity<WGStrikerComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        foreach (var uid in ent.Comp.Glands)
        {
            if (!TryComp<WGStrikeGlandComponent>(uid, out var gland))
                continue;

            var strike = Strike(uid, ent);
            if (!IsBlocked(ent, strike))
                args.PushMarkup(Loc.GetString($"wg-strike-examine-{strike.ToString().ToLowerInvariant()}", ("user", ent.Owner)));
        }
    }
}
