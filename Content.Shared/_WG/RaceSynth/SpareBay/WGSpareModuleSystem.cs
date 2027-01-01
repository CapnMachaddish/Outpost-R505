using Content.Shared.Containers.ItemSlots;
using Content.Shared.Emag.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.EnergySword;
using Content.Shared.Weapons.Misc;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceSynth.SpareBay;

/// <summary>What fits a spare bay cradle, and which of a module's items a Synth can fold out.</summary>
public sealed partial class WGSpareModuleSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSpareCradleComponent, ItemSlotInsertAttemptEvent>(OnInsertAttempt);
    }

    private void OnInsertAttempt(Entity<WGSpareCradleComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (args.SlotEntity == ent.Owner && Refusal(ent, args.Item) != null)
            args.Cancelled = true;
    }

    /// <summary>Why a module doesn't fit, or null when it does.</summary>
    public LocId? Refusal(Entity<WGSpareCradleComponent> cradle, EntityUid module)
    {
        if (!HasComp<BorgModuleComponent>(module))
            return "wg-spare-refuse-not-module";

        // The list alone keeps weapon, faction and xenoborg modules out. The items are looked at as well, so a listed
        // module that is given a weapon later stops fitting.
        if (Prototype(module) is not { } prototype || !cradle.Comp.Modules.Contains(prototype.ID))
            return "wg-spare-refuse-module";

        if (!TryComp(module, out ItemBorgModuleComponent? items))
            return "wg-spare-refuse-no-tools";

        var tools = false;
        var listed = items.Items;
        foreach (var id in listed)
        {
            if (!_prototypes.TryIndex<EntityPrototype>(id, out var item))
                continue;

            if (IsWeapon(item))
                return "wg-spare-refuse-module";

            tools |= IsTool(item);
        }

        return tools ? null : "wg-spare-refuse-no-tools";
    }

    /// <summary>
    /// Whether an item is a fixed tool. A stack or a bag stays in the module: a Synth has two hands of its own for those,
    /// and what is in them could be carried off.
    /// </summary>
    public bool IsTool(EntityPrototype item) =>
        !item.HasComp<StackComponent>(Factory) && !item.HasComp<StorageComponent>(Factory);

    private bool IsWeapon(EntityPrototype item) =>
        item.HasComp<GunComponent>(Factory) || item.HasComp<StunbatonComponent>(Factory) ||
        item.HasComp<TetherGunComponent>(Factory) || item.HasComp<ForceGunComponent>(Factory) ||
        item.HasComp<EnergySwordComponent>(Factory) || item.HasComp<EmagComponent>(Factory);
}