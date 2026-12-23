using Content.Shared.Interaction;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Systems;

/// <summary>Hands out the rounds of an ammo box: one into a free hand, or as many as fit into a bandolier.</summary>
public abstract partial class SharedGunSystem
{
    [Dependency] private SharedStorageSystem _wgStorage = default!;

    private void WgInitializeAmmoBox()
    {
        SubscribeLocalEvent<BallisticAmmoProviderComponent, BeforeRangedInteractEvent>(WgOnBoxInteract);
    }

    /// <summary>
    /// Puts the next round of an ammo box in the user's free hand. False for a gun, an empty box or full hands, which
    /// eject onto the floor as before.
    /// </summary>
    private bool WgCycleIntoHand(EntityUid uid, BallisticAmmoProviderComponent component, EntityUid? user)
    {
        if (user is not { } holder
            || HasComp<GunComponent>(uid)
            || !component.AutoCycle
            || component.InfiniteUnspawned
            || GetBallisticShots(component) == 0
            || !_hands.TryGetEmptyHand(holder, out _))
            return false;

        if (!Timing.IsFirstTimePredicted)
            return true;

        if (WgTakeRound(uid, component, holder) is not { } round)
            return false;

        // A round the client spawned to predict the count; the server's own arrives in the hand.
        if (IsClientSide(round))
            Del(round);
        else
            _hands.PickupOrDrop(holder, round);

        return true;
    }

    /// <summary>Fills a storage that holds rounds but not the box itself, such as a bandolier, from the box.</summary>
    private void WgOnBoxInteract(Entity<BallisticAmmoProviderComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled
            || !args.CanReach
            || !ent.Comp.MayTransfer
            || !ent.Comp.AutoCycle
            || ent.Comp.InfiniteUnspawned
            || HasComp<GunComponent>(ent)
            || !TryComp<StorageComponent>(args.Target, out var storage)
            || !storage.ClickInsert
            || !_whitelistSystem.IsWhitelistFail(storage.Whitelist, ent)
            || !WgStoresRounds(ent.Comp, storage))
            return;

        var attempt = new StorageInteractAttemptEvent(true);
        RaiseLocalEvent(args.Target.Value, ref attempt);
        if (attempt.Cancelled)
            return;

        args.Handled = true;

        // The rounds are only known on the server.
        if (!_netManager.IsServer)
            return;

        var stored = 0;
        while (GetBallisticShots(ent.Comp) > 0 && WgTakeRound(ent, ent.Comp, args.User) is { } round)
        {
            if (_wgStorage.CanInsert(args.Target.Value, round, out _, storage)
                && _wgStorage.Insert(args.Target.Value, round, out _, args.User, storage, playSound: false))
            {
                stored++;
                continue;
            }

            // Back into the box.
            ent.Comp.Entities.Add(round);
            Containers.Insert(round, ent.Comp.Container);
            UpdateBallisticAppearance(ent, ent.Comp);
            DirtyField(ent.Owner, ent.Comp, nameof(BallisticAmmoProviderComponent.Entities));
            break;
        }

        if (stored > 0)
            Audio.PlayPvs(ent.Comp.SoundInsert, args.Target.Value);
        else
            PopupSystem.PopupEntity(Loc.GetString("comp-storage-insufficient-capacity"), args.Target.Value, args.User);
    }

    /// <summary>Whether the box's next round passes the storage's whitelist, by prototype if it isn't spawned yet.</summary>
    private bool WgStoresRounds(BallisticAmmoProviderComponent box, StorageComponent storage)
    {
        if (box.Entities.Count > 0)
            return _whitelistSystem.IsWhitelistPass(storage.Whitelist, box.Entities[^1]);

        if (box.UnspawnedCount <= 0
            || storage.Whitelist?.Tags is not { } allowed
            || box.Proto is not { } round
            || !ProtoManager.TryIndex(round, out var proto)
            || !proto.TryComp<TagComponent>(out var tags, Factory))
            return false;

        foreach (var tag in allowed)
        {
            if (TagSystem.HasTag(tags, tag))
                return true;
        }

        return false;
    }

    private EntityUid? WgTakeRound(EntityUid box, BallisticAmmoProviderComponent component, EntityUid user)
    {
        var taken = new List<(EntityUid? Entity, IShootable Shootable)>();
        RaiseLocalEvent(box, new TakeAmmoEvent(1, taken, Transform(user).Coordinates, user));
        return taken.Count > 0 ? taken[0].Entity : null;
    }
}
