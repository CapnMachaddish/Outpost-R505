using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.WolfChem.Heating;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Temperature;

namespace Content.Server._WG.WolfChem.Heating;

/// <summary>Heats a beaker, jug or glass over a lit welder or lighter, a few kelvin a use.</summary>
public sealed partial class WGFlameHeaterSystem : EntitySystem
{
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFlameHeaterComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<WGFlameHeaterComponent, WGFlameHeatDoAfterEvent>(OnDoAfter);
    }

    private void OnAfterInteract(Entity<WGFlameHeaterComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !CanHeat(ent, target, out _, args.User))
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay,
            new WGFlameHeatDoAfterEvent(), ent, target: target, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnDoAfter(Entity<WGFlameHeaterComponent> ent, ref WGFlameHeatDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (TryHeat(ent, target))
            _popup.PopupEntity(Loc.GetString("wg-flame-heater-heated", ("target", target)), target, args.User);
    }

    /// <summary>Warms the container's contents by one use of the flame. False if it is out, or the container closed or empty.</summary>
    public bool TryHeat(Entity<WGFlameHeaterComponent> ent, EntityUid target)
    {
        if (!CanHeat(ent, target, out var solution))
            return false;

        _solutions.SetTemperature(solution.Value, solution.Value.Comp.Solution.Temperature + ent.Comp.Heat);
        return true;
    }

    private bool CanHeat(EntityUid flame, EntityUid target, [NotNullWhen(true)] out Entity<SolutionComponent>? solution, EntityUid? user = null)
    {
        solution = null;
        var hot = new IsHotEvent();
        RaiseLocalEvent(flame, hot);
        return hot.IsHot
               && _solutions.TryGetFitsInDispenser(target, out solution, out var contents)
               && contents.Volume > FixedPoint2.Zero
               && !_openable.IsClosed(target, user);
    }
}
