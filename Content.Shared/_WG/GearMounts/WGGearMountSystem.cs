using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.GearMounts;

/// <summary>Gives bodies an inventory slot for each of their gear mounts, and lets only the mount's gear in it.</summary>
public sealed partial class WGGearMountSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        // A new entity's state arrives before its inventory is set up, so the slots are made again at startup.
        SubscribeLocalEvent<WGGearMountsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGGearMountsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGGearMountsComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGGearMountsComponent, IsEquippingAttemptEvent>(OnEquipAttempt);
        SubscribeLocalEvent<WGGearMountsComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
    }

    private void OnStartup(Entity<WGGearMountsComponent> ent, ref ComponentStartup args)
    {
        SetSlots(ent, ent.Comp.Mounts);
    }

    /// <summary>The slots go with the component, and what they hold is dropped.</summary>
    private void OnShutdown(Entity<WGGearMountsComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            SetSlots(ent, new List<WGGearMount>());
    }

    private void OnState(Entity<WGGearMountsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.LifeStage >= ComponentLifeStage.Starting)
            SetSlots(ent, ent.Comp.Mounts);
    }

    /// <summary>The mounts a body's parts have, of the types that exist, with those parts' indices.</summary>
    public List<WGGearMount> MountsOf(BodyRigData body)
    {
        var mounts = new List<WGGearMount>();
        for (var i = 0; i < body.Parts.Count; i++)
        {
            if (body.Parts[i].Mount.Length > 0 && _proto.HasIndex<WGGearMountPrototype>(body.Parts[i].Mount))
                mounts.Add(new WGGearMount(i, body.Parts[i].Mount, CleanName(body.Parts[i].Name)));
        }

        return mounts;
    }

    /// <summary>A part's name without what would be markup.</summary>
    private static string CleanName(string name)
    {
        return name.Replace("[", "").Replace("]", "").Trim();
    }

    /// <summary>The first part with a mount of a type that doesn't exist, or -1.</summary>
    public int UnknownMount(BodyRigData body)
    {
        return body.Parts.FindIndex(p => p.Mount.Length > 0 && !_proto.HasIndex<WGGearMountPrototype>(p.Mount));
    }

    /// <summary>Gives a body these mounts and takes away its others, dropping what they hold.</summary>
    public void SetMounts(EntityUid uid, List<WGGearMount> mounts)
    {
        if (TerminatingOrDeleted(uid) || mounts.Count == 0 && !HasComp<WGGearMountsComponent>(uid))
            return;

        var comp = EnsureComp<WGGearMountsComponent>(uid);
        if (comp.Mounts.SequenceEqual(mounts))
            return;

        comp.Mounts = new List<WGGearMount>(mounts);
        Dirty(uid, comp);
        SetSlots(uid, comp.Mounts);
    }

    /// <summary>Whether an item goes on a mount. A pocket leaves that to the inventory, as every pocket slot does.</summary>
    private bool Fits(EntityUid item, string type)
    {
        return type == BodyRigRules.PocketMount
               || TryComp<WGMountGearComponent>(item, out var gear) && gear.Fits.Contains(type);
    }

    private void SetSlots(EntityUid uid, List<WGGearMount> mounts)
    {
        // Where the server decides what is in the slots, the client only follows.
        _inventory.WgSetMountSlots(uid, mounts, _net.IsServer || IsClientSide(uid));
    }

    private static bool TryGetMount(Entity<WGGearMountsComponent> ent, string slot, out WGGearMount mount)
    {
        foreach (var candidate in ent.Comp.Mounts)
        {
            mount = candidate;
            if (candidate.Slot == slot)
                return true;
        }

        mount = default;
        return false;
    }

    private void OnEquipAttempt(Entity<WGGearMountsComponent> ent, ref IsEquippingAttemptEvent args)
    {
        if (args.EquipTarget != ent.Owner || !TryGetMount(ent, args.Slot, out var mount) || Fits(args.Equipment, mount.Type))
            return;

        args.Reason = "inventory-component-can-equip-does-not-fit";
        args.Cancel();
    }

    /// <summary>What is put on without asking, such as by an outfit, has to fit too.</summary>
    private void OnInsertAttempt(Entity<WGGearMountsComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (TryGetMount(ent, args.Container.ID, out var mount) && !Fits(args.EntityUid, mount.Type))
            args.Cancel();
    }
}
