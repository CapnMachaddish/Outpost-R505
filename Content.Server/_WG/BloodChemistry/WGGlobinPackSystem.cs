using Content.Server.Body.Components;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Stacks;

namespace Content.Server._WG.BloodChemistry;

/// <summary>
/// Pours a pack of a <see cref="WGGlobinPackComponent"/> stack into an open container it is used on. A patient, a suit
/// (whose plasma reserve takes the pack on InteractUsing, before this) or anything else is left to the other systems.
/// </summary>
public sealed partial class WGGlobinPackSystem : EntitySystem
{
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stacks = default!;

    public override void Initialize()
    {
        base.Initialize();
        // Before the heal, which refuses a container without a popup; a patient is never a refillable container.
        SubscribeLocalEvent<WGGlobinPackComponent, AfterInteractEvent>(OnAfterInteract,
            before: new[] { typeof(HealingSystem) });
    }

    private void OnAfterInteract(Entity<WGGlobinPackComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || HasComp<BloodstreamComponent>(target) ||
            !_solutions.TryGetRefillableSolution(target, out var soln, out var solution))
            return;

        args.Handled = true;
        if (!_openable.IsClosed(target, args.User))
            TryPour(ent, target, soln.Value, solution, args.User);
    }

    /// <summary>
    /// Empties one pack of the stack into the solution, all of it or none: as many units as the pack restores by hand.
    /// </summary>
    public bool TryPour(Entity<WGGlobinPackComponent> ent, EntityUid target, Entity<SolutionComponent> soln,
        Solution solution, EntityUid? user = null)
    {
        if (!TryComp(ent, out HealingComponent? healing) || healing.ModifyBloodLevel <= 0f ||
            !TryComp(ent, out StackComponent? stack) || stack.Count < 1)
            return false;

        var amount = FixedPoint2.New(healing.ModifyBloodLevel);
        if (solution.AvailableVolume < amount)
        {
            if (user != null)
                _popup.PopupEntity(Loc.GetString("wg-globin-pack-pour-no-room", ("target", target),
                    ("units", amount)), target, user.Value);
            return false;
        }

        if (!_solutions.TryAddReagent(soln, ent.Comp.Reagent.Id, amount))
            return false;

        _stacks.Use(ent, 1, stack);
        if (user != null)
            _popup.PopupEntity(Loc.GetString("wg-globin-pack-poured", ("target", target), ("units", amount)),
                target, user.Value);
        return true;
    }
}
