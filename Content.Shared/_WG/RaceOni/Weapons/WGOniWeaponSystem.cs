using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Wieldable;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.Weapons;

/// <summary>Keeps Oni weapons out of other people's two-handed grip, and the club out of bags.</summary>
public sealed partial class WGOniWeaponSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> DepositBox = "SafetyDepositBox";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniWeaponComponent, WieldAttemptEvent>(OnWield);
        SubscribeLocalEvent<WGOniWeaponComponent, ContainerGettingInsertedAttemptEvent>(OnInsert);
    }

    private void OnWield(Entity<WGOniWeaponComponent> ent, ref WieldAttemptEvent args)
    {
        if (args.Cancelled || HasComp<WGOniArmsComponent>(args.User))
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString(ent.Comp.Refusal, ("item", ent.Owner)), args.User, args.User);
    }

    private void OnInsert(Entity<WGOniWeaponComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (ent.Comp.Unbaggable && args.Container.ID == StorageComponent.ContainerId && HasComp<StorageComponent>(args.Container.Owner)
            && !_tags.HasTag(args.Container.Owner, DepositBox))
            args.Cancel();
    }
}
