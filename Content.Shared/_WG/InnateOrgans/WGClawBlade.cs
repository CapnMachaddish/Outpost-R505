using Content.Shared._Mono.Claws.Components;
using Content.Shared.Actions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Claws held out as a knife: an item that stands for them in the hand and can't be let go.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGClawBladeComponent : Component;

/// <summary>Holds the claws out as a knife, or puts them away.</summary>
public sealed partial class WGClawBladeActionEvent : InstantActionEvent;

/// <summary>Has a body with its claws held out attack with the claws themselves, as with an empty hand.</summary>
public sealed partial class WGClawBladeMeleeSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ClawsComponent, GetMeleeWeaponEvent>(OnGetWeapon);
    }

    private void OnGetWeapon(Entity<ClawsComponent> ent, ref GetMeleeWeaponEvent args)
    {
        if (args.Handled || !HasComp<WGClawBladeComponent>(_hands.GetActiveItem(ent.Owner)))
            return;

        args.Weapon = ent.Owner;
        args.Handled = true;
    }
}
