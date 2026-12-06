using System.Linq;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Part;

namespace Content.Shared._Shitmed.Medical.Surgery;

public abstract partial class SharedSurgerySystem
{
    /// <summary>Whether a part's stump has to be treated before anything can be attached to it.</summary>
    public bool WgStumpBlocksAttachment(EntityUid part)
    {
        return WolfmedStumpBlocksAttachment(part);
    }

    /// <summary>Attaches a limb, which brings a custom body no hand or foot that isn't one of the body's.</summary>
    private void WgAttach(EntityUid body, EntityUid part, string slot, EntityUid limb)
    {
        var attaching = new BodyRigAttachingEvent(limb);
        RaiseLocalEvent(body, ref attaching);
        var done = _body.AttachPart(part, slot, limb);
        if (attaching.Stock is not { } stock)
            return;

        var attached = new BodyRigAttachedEvent(limb, stock, done);
        RaiseLocalEvent(body, ref attached);
    }

    /// <summary>
    /// Whether a custom body's part has no place for what a surgery attaches. Limbs that moved leave the slots their
    /// species had them in behind, and one attached there would belong to no part of the body.
    /// </summary>
    private bool WgHasNoPlaceFor(EntityUid body, EntityUid part, SurgeryPartRemovedConditionComponent condition)
    {
        return condition.Part != BodyPartType.Head
               && TryComp<BodyRigSocketsComponent>(part, out var sockets)
               && sockets.Open.All(socket => socket.Slot != condition.Connection)
               && !_body.GetBodyChildrenOfType(body, condition.Part, symmetry: condition.Symmetry)
                   .Any(limb => HasComp<BodyPartReattachedComponent>(limb.Id) && _body.GetParentPartOrNull(limb.Id) == part);
    }
}
