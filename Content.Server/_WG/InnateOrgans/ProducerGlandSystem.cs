using System.Diagnostics.CodeAnalysis;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Actions;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>What came of drinking from a producer gland.</summary>
public enum WGNurse : byte
{
    Drank, Empty, Full,
}

/// <summary>Producer glands: silk is spun as an arachnid does, and a liquid builds up on food until it is let out.</summary>
public sealed partial class ProducerGlandSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StomachSystem _stomachs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProducerGlandComponent, InnateOrganBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGProducerGlandComponent, InnateOrganWorkingEvent>(OnWorking);
        SubscribeLocalEvent<WGProducerGlandComponent, WGFillContainerActionEvent>(OnFill);
        SubscribeLocalEvent<WGProducerGlandComponent, WGFillContainerDoAfterEvent>(OnFilled);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGProducerGlandComponent, WGInnateOrganComponent>();
        while (query.MoveNext(out var uid, out var gland, out var organ))
        {
            if (gland.Reagent == null || gland.NextRefill > now)
                continue;

            gland.NextRefill = now + gland.RefillInterval;
            if (organ.WorksIn is { } body && !_mobs.IsDead(body))
                Refill((uid, gland), body);
        }
    }

    private void OnBuilt(Entity<WGProducerGlandComponent> ent, ref InnateOrganBuiltEvent args)
    {
        if (!args.Pick.Settings.TryGetValue(ent.Comp.Setting, out var product)
            || !ent.Comp.Liquids.TryGetValue(product, out var reagent))
            return;

        ent.Comp.Reagent = reagent;
        ent.Comp.NextRefill = _timing.CurTime + ent.Comp.RefillInterval;

        // A new registry, as this one may be shared with other organs.
        Comp<WGInnateOrganComponent>(ent).Grants = new ComponentRegistry();
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var tank, out var contents))
            _solutions.TryAddReagent(tank.Value, reagent, contents.AvailableVolume, out _);
    }

    private void OnWorking(Entity<WGProducerGlandComponent> ent, ref InnateOrganWorkingEvent args)
    {
        if (args.Working && ent.Comp.Reagent != null)
        {
            _actions.AddAction(args.Body, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
            return;
        }

        QueueDel(ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
    }

    private void Refill(Entity<WGProducerGlandComponent> ent, EntityUid body)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var tank, out var contents) || contents.AvailableVolume <= 0)
            return;

        if (TryComp<HungerComponent>(body, out var hunger))
        {
            if (_hunger.IsHungerBelowState(body, HungerThreshold.Okay, comp: hunger))
                return;

            _hunger.ModifyHunger(body, -ent.Comp.RefillHunger, hunger);
        }

        _solutions.TryAddReagent(tank.Value, ent.Comp.Reagent!.Value, ent.Comp.RefillAmount, out _);
    }

    /// <summary>What a body's working gland makes, or null if it has none or spins silk.</summary>
    public ProtoId<ReagentPrototype>? Liquid(EntityUid body) => Gland(body)?.Comp.Reagent;

    private Entity<WGProducerGlandComponent>? Gland(EntityUid body)
    {
        foreach (var (organ, _) in _body.GetBodyOrgans(body))
        {
            if (TryComp<WGProducerGlandComponent>(organ, out var gland) && gland.Reagent != null
                && CompOrNull<WGInnateOrganComponent>(organ)?.WorksIn == body)
                return (organ, gland);
        }

        return null;
    }

    /// <summary>Has somebody swallow a mouthful straight from a body's gland.</summary>
    public WGNurse Nurse(EntityUid body, EntityUid drinker, FixedPoint2 amount)
    {
        if (Gland(body) is not { } gland
            || !_solutions.TryGetSolution(gland.Owner, gland.Comp.Solution, out var tank, out var contents)
            || contents.Volume <= 0)
            return WGNurse.Empty;

        amount = FixedPoint2.Min(amount, contents.Volume);
        var sample = new Solution(gland.Comp.Reagent!.Value, amount);
        foreach (var stomach in _body.GetBodyOrganEntityComps<StomachComponent>((drinker, null)))
        {
            if (!_stomachs.CanTransferSolution(stomach, sample, stomach))
                continue;

            var mouthful = _solutions.SplitSolution(tank.Value, amount);
            _reactive.DoEntityReaction(drinker, mouthful, ReactionMethod.Ingestion);
            _stomachs.TryTransferSolution(stomach, mouthful, stomach);
            return WGNurse.Drank;
        }

        return WGNurse.Full;
    }

    private void OnFill(Entity<WGProducerGlandComponent> ent, ref WGFillContainerActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.Performer;
        if (!_hands.TryGetActiveItem(user, out var held) || !CanFill(ent, user, held.Value, out _, out _))
        {
            if (held == null)
                _popup.PopupEntity(Loc.GetString("wg-producer-no-container"), user, user);

            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.FillTime, new WGFillContainerDoAfterEvent(), ent, used: held)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnFilled(Entity<WGProducerGlandComponent> ent, ref WGFillContainerDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        args.Handled = true;
        var user = args.User;
        if (!TryComp<WGInnateOrganComponent>(ent, out var organ)
            || organ.WorksIn != user
            || !CanFill(ent, user, used, out var tank, out var target))
            return;

        var amount = FixedPoint2.Min(tank.Value.Comp.Solution.Volume, target.Value.Comp.Solution.AvailableVolume);
        _solutions.TryAddSolution(target.Value, _solutions.SplitSolution(tank.Value, amount));
        _audio.PlayPvs(ent.Comp.FillSound, user);
        _popup.PopupEntity(Loc.GetString("wg-producer-filled", ("amount", amount), ("container", used)), user, user);
    }

    /// <summary>Whether the gland can be emptied into a container; tells the user why not.</summary>
    private bool CanFill(Entity<WGProducerGlandComponent> ent,
        EntityUid user,
        EntityUid container,
        [NotNullWhen(true)] out Entity<SolutionComponent>? tank,
        [NotNullWhen(true)] out Entity<SolutionComponent>? target)
    {
        target = null;
        string? problem = null;
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out tank, out var contents) || contents.Volume <= 0)
            problem = "wg-producer-empty";
        else if (_openable.IsClosed(container, user))
            return false; // It says so itself.
        else if (!_solutions.TryGetRefillableSolution(container, out target, out var room))
            problem = "wg-producer-no-container";
        else if (room.AvailableVolume <= 0)
            problem = "wg-producer-full";

        if (problem == null)
            return tank != null && target != null;

        _popup.PopupEntity(Loc.GetString(problem), user, user);
        return false;
    }
}
