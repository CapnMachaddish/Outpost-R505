using Content.Server.Storage.Components;
using Content.Shared._WG.RMCCore.Inventory;
using Content.Shared._WG.Tugs;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Tugs;

/// <summary>Strapping a pulled crate to a trolley's bed and taking it off.</summary>
public sealed partial class WGTugSystem
{
    /// <summary>How close the user and the crate must be to the trolley.</summary>
    private const float CargoReach = 2f;

    private void OnTrolleyInit(Entity<WGTugTrolleyComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Cargo = _containers.EnsureContainer<ContainerSlot>(ent, ent.Comp.ContainerId);
    }

    private void OnTrolleyInteractUsing(Entity<WGTugTrolleyComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsCargo(ent, args.Used))
            return;

        args.Handled = true;
        StartLoadFromClick(ent, args.User, args.Used);
    }

    /// <summary>A click on a trolley or tug with the hand pulling something goes to the pulled entity, not to its virtual item.</summary>
    private void OnPulledShouldHandle(Entity<PullableComponent> ent, ref ShouldHandleVirtualItemInteractEvent args)
    {
        if (ent.Comp.Puller != args.Event.User || args.Event.Target is not { } target || target == ent.Owner)
            return;

        if (HasComp<WGTugTrolleyComponent>(target) || HasComp<WGTugTrolleyComponent>(ent) && HasComp<WGTugComponent>(target))
            args.Handle = true;
    }

    /// <summary>Clicking a trolley or tug with the hand pulling a trolley couples it on; pulling a crate, straps the crate onto a trolley.</summary>
    private void OnPulledBeforeRangedInteract(Entity<PullableComponent> ent, ref BeforeRangedInteractEvent args)
    {
        // A held crate is the used entity itself and goes through the trolley's interact-using instead.
        if (args.Handled || !args.CanReach || ent.Comp.Puller != args.User ||
            args.Target is not { } target || target == ent.Owner)
        {
            return;
        }

        if (TryComp(ent, out WGTugTrolleyComponent? pulledTrolley))
        {
            if (!HasComp<WGTugComponent>(target) && !HasComp<WGTugTrolleyComponent>(target))
                return;

            args.Handled = true;
            CoupleFromClick((ent, pulledTrolley), target, args.User);
            return;
        }

        if (!TryComp(target, out WGTugTrolleyComponent? trolley))
            return;

        args.Handled = true;
        StartLoadFromClick((target, trolley), args.User, ent);
    }

    private void StartLoadFromClick(Entity<WGTugTrolleyComponent> trolley, EntityUid user, EntityUid crate)
    {
        if (!IsCargo(trolley, crate))
            Popup(trolley, user, "wg-trolley-load-not-cargo");
        else if (trolley.Comp.Cargo?.ContainedEntity != null)
            Popup(trolley, user, "wg-trolley-load-full");
        else if (IsTrainMoving(trolley))
            Popup(trolley, user, "wg-trolley-moving");
        else if (!IsNear(crate, trolley))
            Popup(trolley, user, "wg-trolley-load-far");
        else
            StartCargoDoAfter(trolley, user, crate);
    }

    private void OnCargoInserted(Entity<WGTugTrolleyComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == ent.Comp.ContainerId)
            EnsureComp<WGTrolleyCargoComponent>(args.Entity).Trolley = ent;
    }

    private void OnCargoRemoved(Entity<WGTugTrolleyComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == ent.Comp.ContainerId && !TerminatingOrDeleted(args.Entity))
            RemComp<WGTrolleyCargoComponent>(args.Entity);
    }

    private void OnCargoGetVerbs(Entity<WGTrolleyCargoComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        // A contained crate is never accessible, so reach is checked against the trolley.
        if (!args.CanInteract || !TryComp(ent.Comp.Trolley, out WGTugTrolleyComponent? comp) ||
            comp.Cargo?.ContainedEntity != ent.Owner || !IsNear(args.User, ent.Comp.Trolley))
        {
            return;
        }

        Entity<WGTugTrolleyComponent> trolley = (ent.Comp.Trolley, comp);
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-trolley-verb-unload"),
            // Above the crate's own verbs, so alt-click picks this one.
            Priority = 10,
            Act = () =>
            {
                if (IsTrainMoving(trolley))
                    Popup(trolley, user, "wg-trolley-moving");
                else
                    StartCargoDoAfter(trolley, user, null);
            },
        });
    }

    private void AddCargoVerbs(Entity<WGTugTrolleyComponent> ent, EntityUid user, GetVerbsEvent<AlternativeVerb> args)
    {
        // Pulling a crate puts a virtual item in the user's hand; that is not a held item.
        if (args.Using is { } held && !HasComp<VirtualItemComponent>(held))
            return;

        if (ent.Comp.Cargo?.ContainedEntity != null)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("wg-trolley-verb-unload"),
                Priority = 2,
                Act = () => StartCargoDoAfter(ent, user, null),
            });
            return;
        }

        if (!TryComp(user, out PullerComponent? puller) || puller.Pulling is not { } crate || !CanLoad(ent, user, crate))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-trolley-verb-load"),
            Priority = 2,
            Act = () => StartCargoDoAfter(ent, user, crate),
        });
    }

    /// <summary>Starts strapping the crate on, or taking the current one off when no crate is given.</summary>
    private void StartCargoDoAfter(Entity<WGTugTrolleyComponent> trolley, EntityUid user, EntityUid? crate)
    {
        if (crate is { } c ? !CanLoad(trolley, user, c) : !CanUnload(trolley, user))
            return;

        DoAfterEvent ev = crate == null ? new WGTrolleyUnloadDoAfterEvent() : new WGTrolleyLoadDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, user, trolley.Comp.CargoDelay, ev, trolley, target: trolley, used: crate)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = false,
            DuplicateCondition = DuplicateConditions.SameEvent | DuplicateConditions.SameTarget,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            Popup(trolley, user, crate == null ? "wg-trolley-unload-start" : "wg-trolley-load-start");
    }

    private void OnLoadDoAfter(Entity<WGTugTrolleyComponent> ent, ref WGTrolleyLoadDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } crate)
            return;

        args.Handled = true;
        if (!CanLoad(ent, args.User, crate))
            return;

        TryLoad(ent, crate, args.User);
    }

    private void OnUnloadDoAfter(Entity<WGTugTrolleyComponent> ent, ref WGTrolleyUnloadDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!CanUnload(ent, args.User))
            return;

        // Not the user's own coordinates: a user buckled to a seat is parented to it.
        var offset = _random.NextAngle().ToWorldVec() * 0.8f;
        TryUnload(ent, _transform.GetMoverCoordinates(args.User).Offset(offset), args.User);
    }

    /// <summary>Straps a crate to the trolley's bed, out of the user's hands if they hold it.</summary>
    public bool TryLoad(Entity<WGTugTrolleyComponent> trolley, EntityUid crate, EntityUid? user = null)
    {
        if (trolley.Comp.Cargo is not { ContainedEntity: null } slot || !IsCargo(trolley, crate))
            return false;

        if (user is { } holder && _hands.IsHolding(holder, crate))
            return _hands.TryDropIntoContainer(holder, crate, slot, checkActionBlocker: false);

        if (TryComp(crate, out PullableComponent? pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(crate, pullable);

        return _containers.Insert(crate, slot);
    }

    /// <summary>Takes the trolley's crate off into the user's hands if they can hold it, else sets it down at the given place.</summary>
    public bool TryUnload(Entity<WGTugTrolleyComponent> trolley, EntityCoordinates coordinates, EntityUid? user = null)
    {
        if (trolley.Comp.Cargo?.ContainedEntity is not { } crate || !_containers.Remove(crate, trolley.Comp.Cargo))
            return false;

        _transform.SetCoordinates(crate, coordinates);
        // MultiHandedItem refuses the pickup unless both hands are free, leaving the crate on the floor.
        if (user is { } holder && HasComp<ItemComponent>(crate))
            _hands.TryPickupAnyHand(holder, crate);

        return true;
    }

    private bool CanLoad(Entity<WGTugTrolleyComponent> trolley, EntityUid user, EntityUid crate)
    {
        return trolley.Comp.Cargo is { ContainedEntity: null } slot &&
               !TerminatingOrDeleted(crate) &&
               (!_containers.IsEntityInContainer(crate) || _hands.IsHolding(user, crate)) &&
               IsCargo(trolley, crate) &&
               !IsTrainMoving(trolley) &&
               IsNear(user, trolley) &&
               IsNear(crate, trolley) &&
               _containers.CanInsert(crate, slot);
    }

    private bool CanUnload(Entity<WGTugTrolleyComponent> trolley, EntityUid user)
    {
        return trolley.Comp.Cargo?.ContainedEntity != null && !IsTrainMoving(trolley) && IsNear(user, trolley);
    }

    /// <summary>Cargo is a loose crate, closed if it opens, whose prototype is, or inherits from, one of the trolley's crate parents.</summary>
    private bool IsCargo(Entity<WGTugTrolleyComponent> trolley, EntityUid uid)
    {
        if (Transform(uid).Anchored ||
            TryComp(uid, out EntityStorageComponent? storage) && storage.Open ||
            !TryComp(uid, out MetaDataComponent? meta) || meta.EntityPrototype is not { } prototype)
        {
            return false;
        }

        foreach (var (id, _) in _prototypes.EnumerateAllParents<EntityPrototype>(prototype.ID, includeSelf: true))
        {
            if (trolley.Comp.CrateParents.Contains(id))
                return true;
        }

        return false;
    }

    private bool IsTrainMoving(Entity<WGTugTrolleyComponent> trolley)
    {
        return trolley.Comp.Tug is { } tug && IsMoving(tug);
    }

    private bool IsNear(EntityUid first, EntityUid second)
    {
        var a = _transform.GetMapCoordinates(first);
        var b = _transform.GetMapCoordinates(second);
        return a.MapId == b.MapId && (a.Position - b.Position).Length() <= CargoReach;
    }
}
