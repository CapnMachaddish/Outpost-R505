using Content.Shared._Shitmed.Cybernetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;

namespace Content.Shared.Cuffs;

// Hands an EMP has switched off are still there to be cuffed.
public abstract partial class SharedCuffableSystem
{
    [Dependency] private SharedBodySystem _wgBody = default!;

    /// <summary>How many hands cuffs can close on: the ones in use and the ones an EMP has switched off.</summary>
    private int WgHandsToCuff(EntityUid uid, HandsComponent? hands)
    {
        return (hands?.Count ?? 0) + WgShortedHands(uid);
    }

    /// <summary>How many hands are off because an EMP shorted them or the arm they are on.</summary>
    private int WgShortedHands(EntityUid uid)
    {
        var count = 0;
        foreach (var (hand, part) in _wgBody.GetBodyChildrenOfType(uid, BodyPartType.Hand))
        {
            if (WgShorted(hand) && !_wgBody.WgHandWorks((hand, part)))
                count++;
        }

        return count;
    }

    /// <summary>Whether an EMP has switched off a hand or any of the arms it hangs from.</summary>
    private bool WgShorted(EntityUid hand)
    {
        for (EntityUid? part = hand; part is { } on; part = _wgBody.GetParentPartOrNull(on))
        {
            if (TryComp<CyberneticsComponent>(on, out var cybernetics) && cybernetics.Disabled
                && TryComp<BodyPartComponent>(on, out var comp) && comp.PartType is BodyPartType.Hand or BodyPartType.Arm)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A hand that was off when it was cut off changes no hand count, so the cuffs are checked here too.</summary>
    private void WgOnPartRemoved(Entity<CuffableComponent> ent, ref BodyPartRemovedEvent args)
    {
        // Checked before the cuffs: a client can delete a body whose cuff container was never made.
        if (_net.IsClient || TerminatingOrDeleted(ent) || ent.Comp.CuffedHandCount == 0)
            return;

        var ev = new HandCountChangedEvent(ent);
        OnHandCountChanged(ent, ref ev);
    }

    /// <summary>Binds hands that came back while their owner was cuffed.</summary>
    private void WgBindReturnedHands(Entity<CuffableComponent> ent)
    {
        if (ent.Comp.CuffedHandCount == 0 || !TryComp<HandsComponent>(ent, out var hands))
            return;

        // Each pair binds its own two hands, so taking one pair off frees only those.
        var most = WgBindsAll(ent) ? hands.Count : 2;
        foreach (var cuffs in ent.Comp.Container.ContainedEntities)
        {
            var bound = 0;
            foreach (var hand in _hands.EnumerateHands(ent, hands))
            {
                if (TryComp<VirtualItemComponent>(hand.HeldEntity, out var held) && held.BlockingEntity == cuffs)
                    bound++;
            }

            for (; bound < most; bound++)
            {
                if (!_virtualItem.TrySpawnVirtualItemInHand(cuffs, ent, out var item))
                    return;

                EnsureComp<UnremoveableComponent>(item.Value);
            }
        }
    }
}
