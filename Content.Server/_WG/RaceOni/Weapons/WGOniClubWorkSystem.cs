using Content.Server.Construction;
using Content.Shared._WG.RaceOni.Weapons;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;

namespace Content.Server._WG.RaceOni.Weapons;

/// <summary>Only an Oni can band and stud a club. The steps themselves are ordinary construction.</summary>
public sealed partial class WGOniClubWorkSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniWeaponComponent, InteractUsingEvent>(OnWorked, before: new[] { typeof(ConstructionSystem) });
    }

    private void OnWorked(Entity<WGOniWeaponComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || HasComp<WGOniArmsComponent>(args.User) || !HasComp<StackComponent>(args.Used))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-oni-weapon-work"), ent, args.User);
    }
}
