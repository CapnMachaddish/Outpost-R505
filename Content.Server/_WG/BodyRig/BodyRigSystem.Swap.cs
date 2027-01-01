using System.Linq;
using System.Numerics;
using Content.Shared._Shitmed.BodyEffects.Subsystems;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BodyRig;

// Other limbs in place of a body's own: each stands for the same part, hangs from the same one and carries what hung
// from the one it replaces.
public sealed partial class BodyRigSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>Set while a limb is replaced, so that its parts aren't taken for lost and found.</summary>
    private bool _swapping;

    /// <summary>The limb a fitted body has as the nth of a type and side, counted over its parts; null while it is off.</summary>
    public EntityUid? LimbAt(Entity<BodyRigLimbsComponent> ent, BodyPartType type, BodyPartSymmetry side, int n)
    {
        if (ent.Comp.Body is not { } rig)
            return null;

        var parts = BodyRigRules.Limbs(rig, type, side);
        return n >= 0
               && n < parts.Count
               && ent.Comp.Shows.TryGetValue(parts[n], out var limb)
               && CompOrNull<BodyPartComponent>(limb)?.Body == ent.Owner
            ? limb
            : null;
    }

    /// <summary>
    /// Replaces a limb of a fitted body with a new one of the prototype. The hands and feet drawn on it become the ones
    /// that limb comes with, if it does, and everything else on it moves over.
    /// </summary>
    /// <returns>The new limb, or null if there is none.</returns>
    public EntityUid? ReplaceLimb(Entity<BodyRigLimbsComponent> ent, EntityUid old, EntProtoId proto)
    {
        if (ent.Comp.Body is not { } rig
            || !TryComp<BodyComponent>(ent, out var body)
            || !ent.Comp.Parts.TryGetValue(old, out var index)
            || !TryComp<BodyPartComponent>(old, out var oldPart)
            || _body.GetParentPartAndSlotOrNull(old) is not { } at)
        {
            return null;
        }

        var limb = SpawnAttachedTo(proto, new EntityCoordinates(ent, Vector2.Zero));
        if (!TryComp<BodyPartComponent>(limb, out var part) || part.PartType != oldPart.PartType)
        {
            Del(limb);
            return null;
        }

        part.Symmetry = oldPart.Symmetry;

        // The body says what hangs from the limb, so it makes nothing of its own.
        var stock = CompOrNull<GenerateChildPartComponent>(limb);
        stock?.Active = true;

        var hanging = _body.GetBodyPartChildren(old, oldPart)
            .Where(child => _body.GetParentPartOrNull(child.Id) == old)
            .Select(child => (child.Id, Slot: _body.GetParentPartAndSlotOrNull(child.Id)!.Value.Slot))
            .ToList();

        var aside = FreeSlot(ent, oldPart);
        var had = TryComp<BodyPartComponent>(at.Parent, out var carrier) && carrier.Children.ContainsKey(aside);
        _swapping = true;
        try
        {
            // Out of its slot first, with all that hangs from it still on the body.
            if (!_body.WgMovePart(old, at.Parent, aside)
                || !_body.TryCreatePartSlotAndAttach(at.Parent, at.Slot, limb, part.PartType))
            {
                Log.Error($"Could not replace {ToPrettyString(old)} of {ToPrettyString(ent)} with {proto}");
                Del(limb);
                return null;
            }

            foreach (var (child, slot) in hanging)
            {
                _body.WgMovePart(child, limb, slot);
            }

            _body.WgCutLoose(ent, old, body);

            // Cut loose a hand keeps what it holds, which is the new one's; the one it was while aside held nothing.
            if (oldPart.PartType == BodyPartType.Hand)
                _hands.RemoveHand(ent, SharedBodySystem.GetPartSlotContainerId(aside));

            // Nothing of the body goes in that slot, so nothing is to be put there.
            if (!had && carrier != null)
                _body.WgRemoveSlot((at.Parent, carrier), aside);
        }
        finally
        {
            _swapping = false;
        }

        ent.Comp.Parts.Remove(old);
        ent.Comp.Granted.Remove(old);
        ent.Comp.Parts[limb] = index;
        ent.Comp.Shows[index] = limb;
        GiveAbilities(ent, limb, index, rig);
        Grant(ent, limb);
        Describe(limb, index, rig);
        UpdateSockets(ent);

        if (stock != null && PartOf(stock.Id) is { } kind)
        {
            foreach (var (child, _) in hanging)
            {
                if (TryComp<BodyPartComponent>(child, out var childPart)
                    && childPart.PartType == kind.PartType
                    && childPart.Symmetry == kind.Symmetry
                    && ReplaceLimb(ent, child, stock.Id) is { } own)
                {
                    stock.ChildPart ??= own;
                }
            }
        }

        return limb;
    }

    /// <summary>Whether a body has the limbs of a custom body.</summary>
    public bool IsFitted(EntityUid uid)
    {
        return CompOrNull<BodyRigLimbsComponent>(uid)?.Body != null;
    }

    /// <summary>The name of the hand a limb holds things with: its own, else that of the first hand on it.</summary>
    public string? HandOf(EntityUid body, EntityUid limb)
    {
        if (CompOrNull<BodyRigLimbsComponent>(body)?.Granted.GetValueOrDefault(limb)?.Hand is { } own)
            return own;

        foreach (var (_, part) in _body.GetBodyPartChildren(limb))
        {
            if (part is { PartType: BodyPartType.Hand, ParentSlot: { } slot })
                return SharedBodySystem.GetPartSlotContainerId(slot.Id);
        }

        return null;
    }

    /// <summary>
    /// Notes that a limb of a fitted body is being taken off without it reading as an injury. False for one that can't
    /// come off, as the torso or the head is drawn on it.
    /// </summary>
    public bool Lose(Entity<BodyRigLimbsComponent> ent, EntityUid limb)
    {
        if (ent.Comp.Parts.TryGetValue(limb, out var index) && (ent.Comp.Core & 1UL << index) != 0)
            return false;

        foreach (var (part, _) in _body.GetBodyPartChildren(limb))
        {
            SetPresent(ent, part, false);
            Revoke(ent, part);
        }

        return true;
    }

    /// <summary>Lists what a fitted body lacks after a limb was taken off without it reading as an injury.</summary>
    public void Lost(Entity<BodyRigLimbsComponent> ent)
    {
        UpdateSockets(ent);
    }

    /// <summary>The limbs a body is built with, by type and side.</summary>
    private Dictionary<(BodyPartType, BodyPartSymmetry), EntProtoId> NaturalLimbs(Entity<BodyComponent> ent)
    {
        var limbs = new Dictionary<(BodyPartType, BodyPartSymmetry), EntProtoId>();
        if (ent.Comp.Prototype is not { } id || !_prototypes.TryIndex(id, out var body))
            return limbs;

        foreach (var slot in body.Slots.Values)
        {
            if (slot.Part is { } limb && PartOf(limb) is { } part)
                limbs.TryAdd((part.PartType, part.Symmetry), limb);
        }

        return limbs;
    }

    /// <summary>The body part a prototype is, if it is one.</summary>
    private BodyPartComponent? PartOf(EntProtoId id)
    {
        return _prototypes.TryIndex(id, out var proto) && proto.TryComp(out BodyPartComponent? part, EntityManager.ComponentFactory)
            ? part
            : null;
    }
}
