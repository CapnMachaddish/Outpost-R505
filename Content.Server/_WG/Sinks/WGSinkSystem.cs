using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.Liquids;
using Content.Server.Popups;
using Content.Shared._WG.Sinks;
using Content.Shared.Audio;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Timing;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Sinks;

/// <summary>Washes hands at a sink, and wets and wrings out rags, towels and mops there.</summary>
public sealed partial class WGSinkSystem : EntitySystem
{
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGCoatingSystem _coats = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly SpriteSpecifier WashIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/bubbles.svg.192dpi.png"));
    private static readonly SpriteSpecifier WringIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/spill.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSinkComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGSinkComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<WGSinkComponent, WGSinkWashDoAfterEvent>(OnWashed);
        SubscribeLocalEvent<WGSinkComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
    }

    private void OnInteractUsing(Entity<WGSinkComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.Tap || !TryComp<AbsorbentComponent>(args.Used, out var cloth))
            return;

        args.Handled = true;
        Soak(ent, (args.Used, cloth), args.User);
    }

    private void OnInteractHand(Entity<WGSinkComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.Tap)
            return;

        args.Handled = true;
        StartWashing(ent, args.User);
    }

    private void OnGetVerbs(Entity<WGSinkComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!ent.Comp.Tap || !args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null)
            return;

        var user = args.User;
        if (args.Using is not { } used)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("wg-sink-verb-wash"),
                Icon = WashIcon,
                Act = () => StartWashing(ent, user),
            });
            return;
        }

        if (!TryComp<AbsorbentComponent>(used, out var cloth) ||
            !_solutions.TryGetSolution(used, AbsorbentComponent.SolutionName, out _, out var held) || held.Volume <= 0)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-sink-verb-wring"),
            Icon = WringIcon,
            Act = () => WringOut(ent, (used, cloth), user),
        });
    }

    /// <summary>Wrings everything but water out of a rag, towel or mop, then fills it from the tap.</summary>
    private void Soak(Entity<WGSinkComponent> ent, Entity<AbsorbentComponent> cloth, EntityUid user)
    {
        if (_useDelay.IsDelayed(cloth.Owner) ||
            !_solutions.TryGetSolution(cloth.Owner, AbsorbentComponent.SolutionName, out var held, out var mix) ||
            !_solutions.TryGetDrainableSolution(ent.Owner, out var tank, out var water))
            return;

        var dirty = mix.Volume - mix.GetTotalPrototypeQuantity(Water);
        var wrung = Drain(ent, held.Value, dirty, keepWater: true);
        var drawn = FixedPoint2.Min(mix.AvailableVolume, water.Volume);
        if (drawn > 0)
            _solutions.TryAddSolution(held.Value, _solutions.SplitSolution(tank.Value, drawn));

        if (wrung > 0 || drawn > 0)
            Splash(ent, cloth);

        var message = drawn > 0 ? "wg-sink-wet"
            : wrung < dirty ? "wg-sink-drain-full"
            : mix.AvailableVolume > 0 ? "wg-sink-empty"
            : "wg-sink-soaked";
        _popup.PopupEntity(Loc.GetString(message, ("item", cloth.Owner)), ent, user);
    }

    private void WringOut(Entity<WGSinkComponent> ent, Entity<AbsorbentComponent> cloth, EntityUid user)
    {
        if (_useDelay.IsDelayed(cloth.Owner) ||
            !_solutions.TryGetSolution(cloth.Owner, AbsorbentComponent.SolutionName, out var held, out var mix) ||
            mix.Volume <= 0)
            return;

        if (Drain(ent, held.Value, mix.Volume, keepWater: false) <= 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-sink-drain-full"), ent, user);
            return;
        }

        Splash(ent, cloth);
        _popup.PopupEntity(Loc.GetString("wg-sink-wrung", ("item", cloth.Owner)), ent, user);
    }

    /// <summary>Moves up to an amount of a held liquid into the drain, as far as it has room. Returns how much went.</summary>
    private FixedPoint2 Drain(EntityUid sink, Entity<SolutionComponent> held, FixedPoint2 amount, bool keepWater)
    {
        if (!TryComp<DrainComponent>(sink, out var drain) ||
            !_solutions.TryGetSolution(sink, drain.SolutionName, out var buffer, out var contents))
            return FixedPoint2.Zero;

        amount = FixedPoint2.Min(amount, contents.AvailableVolume);
        if (amount <= 0)
            return FixedPoint2.Zero;

        var waste = keepWater
            ? _solutions.SplitSolutionWithout(held, amount, Water)
            : _solutions.SplitSolution(held, amount);
        var volume = waste.Volume;
        _solutions.TryAddSolution(buffer.Value, waste);
        _ambient.SetAmbience(sink, true);
        return volume;
    }

    private void Splash(EntityUid sink, Entity<AbsorbentComponent> cloth)
    {
        _audio.PlayPvs(cloth.Comp.TransferSound, sink);
        if (TryComp<UseDelayComponent>(cloth.Owner, out var delay))
            _useDelay.TryResetDelay((cloth.Owner, delay));
    }

    private void StartWashing(Entity<WGSinkComponent> ent, EntityUid user)
    {
        if (!TryGetCleanWater(ent, ent.Comp.WashCost, user, out _))
            return;

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.WashTime, new WGSinkWashDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnWashed(Entity<WGSinkComponent> ent, ref WGSinkWashDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!TryGetCleanWater(ent, ent.Comp.WashCost, args.User, out var tank))
            return;

        _solutions.SplitSolution(tank.Value, ent.Comp.WashCost);
        var clothes = _coats.WashHands(args.User);
        _audio.PlayPvs(ent.Comp.WashSound, ent);
        var message = clothes is { } item
            ? Loc.GetString("wg-sink-washed-clothes", ("item", item))
            : Loc.GetString("wg-sink-washed");
        _popup.PopupEntity(message, ent, args.User);
    }

    /// <summary>Gets a sink's tank if it holds an amount of nothing but water, else tells the user why not.</summary>
    public bool TryGetCleanWater(Entity<WGSinkComponent> ent,
        FixedPoint2 amount,
        EntityUid user,
        [NotNullWhen(true)] out Entity<SolutionComponent>? tank)
    {
        string? refusal = null;
        if (!_solutions.TryGetDrainableSolution(ent.Owner, out tank, out var water) || water.Volume < amount)
            refusal = "wg-sink-empty";
        else if (water.GetTotalPrototypeQuantity(Water) != water.Volume)
            refusal = "wg-sink-dirty";

        if (refusal == null)
            return tank != null;

        _popup.PopupEntity(Loc.GetString(refusal), ent, user);
        tank = null;
        return false;
    }
}
