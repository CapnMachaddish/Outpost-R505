using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Interaction;
using Content.Shared.Popups;

namespace Content.Server._WG.RaceDiona;

/// <summary>A planter a Diona stands rooted in, which takes no seeds until it leaves.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGRootedPlanterComponent : Component
{
    [ViewVariables]
    public EntityUid Diona;
}

/// <summary>Keeps seeds out of a planter a Diona stands in.</summary>
public sealed partial class WGRootedPlanterSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRootedPlanterComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(PlantHolderSystem)]);
    }

    /// <summary>Whether a Diona stands rooted in it right now.</summary>
    public bool IsTaken(EntityUid planter)
    {
        return TryComp<WGRootedPlanterComponent>(planter, out var taken)
               && TryComp<WGRootedComponent>(taken.Diona, out var rooted) && rooted.Planter == planter;
    }

    private void OnInteractUsing(Entity<WGRootedPlanterComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<SeedComponent>(args.Used) || !IsTaken(ent))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-diona-root-planter-taken"), ent, args.User);
    }
}
