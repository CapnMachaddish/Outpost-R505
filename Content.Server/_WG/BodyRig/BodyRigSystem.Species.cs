using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;

namespace Content.Server._WG.BodyRig;

// Back to the species' own limbs, for a body that is given another appearance, as a DNA scrambler does. The species'
// shape is fitted like any custom body's, so what it lacks is made, what it has too much of goes and the rest moves.
public sealed partial class BodyRigSystem
{
    /// <summary>Takes back all a custom body gave its wearer, and gives it the limbs of its species.</summary>
    private void RestoreSpecies(EntityUid uid)
    {
        if (!TryComp<BodyRigLimbsComponent>(uid, out var limbs)
            || limbs.Body == null
            || !TryComp<BodyComponent>(uid, out var body)
            || SpeciesShape((uid, body), limbs) is not { } shape)
        {
            GiveUpBody(uid);
            return;
        }

        FitLimbs(uid, string.Empty, shape);
        ToOwnSlots((uid, body));
        GiveUpBody(uid);

        // A leg it had lost is still lost, and it goes as one of its species does without.
        if (MetaData(uid).EntityPrototype is not { } proto || !proto.TryComp(out BodyComponent? own, EntityManager.ComponentFactory))
            return;

        _body.WgSetRequiredLegs((uid, body), own.RequiredLegs);
        _body.UpdateMovementSpeed(uid, body);
        if (body.RequiredLegs > 0 && body.LegEntities.Count == 0)
            _standing.Down(uid);
    }

    /// <summary>
    /// Moves limbs that were one of several into the slots their species has for them. Without a number to a slot, one
    /// that is lost later finds its way back.
    /// </summary>
    private void ToOwnSlots(Entity<BodyComponent> ent)
    {
        // Nothing is required meanwhile, so moving a leg doesn't knock the body down.
        var required = ent.Comp.RequiredLegs;
        _body.WgSetRequiredLegs(ent, 0);
        foreach (var (part, comp) in _body.GetBodyChildren(ent, ent.Comp).ToList())
        {
            // A hand is known by the slot it is in.
            if (comp.PartType is BodyPartType.Torso or BodyPartType.Head or BodyPartType.Hand or BodyPartType.Other
                || _body.GetParentPartAndSlotOrNull(part) is not { } at
                || !TryComp<BodyPartComponent>(at.Parent, out var parent))
            {
                continue;
            }

            var name = _body.GetSlotFromBodyPart(comp);
            if (at.Slot == name || FreeSlot(ent, comp) != name)
                continue;

            if (_body.WgMovePart(part, at.Parent, name))
                _body.WgRemoveSlot((at.Parent, parent), at.Slot);
            else
                Log.Error($"Could not move {ToPrettyString(part)} of {ToPrettyString(ent)} to its own slot");
        }

        _body.WgSetRequiredLegs(ent, required);
    }

    /// <summary>The body a species is built with, as parts without art; without the limbs a wearer has lost and has none left of.</summary>
    private BodyRigData? SpeciesShape(Entity<BodyComponent> ent, BodyRigLimbsComponent limbs)
    {
        if (ent.Comp.Prototype is not { } id || !_prototypes.TryIndex(id, out var kind) || !kind.Slots.ContainsKey(kind.Root))
            return null;

        var shape = new BodyRigData();
        var found = new HashSet<string> { kind.Root };
        var queue = new Queue<(string Slot, int Parent)>();
        queue.Enqueue((kind.Root, -1));
        while (queue.TryDequeue(out var at))
        {
            var slot = kind.Slots[at.Slot];
            if (slot.Part is not { } limb
                || PartOf(limb) is not { } part
                || part.PartType == BodyPartType.Other
                || IsLost(ent, limbs, part))
            {
                continue;
            }

            shape.Parts.Add(new BodyRigPart
            {
                Kind = part.PartType switch
                {
                    BodyPartType.Torso => BodyRigKind.Torso,
                    BodyPartType.Head => BodyRigKind.Head,
                    _ => BodyRigRules.KindOf(part.PartType),
                },
                Side = part.Symmetry switch
                {
                    BodyPartSymmetry.Left => BodyRigSide.Left,
                    BodyPartSymmetry.Right => BodyRigSide.Right,
                    _ => BodyRigSide.Middle,
                },
                Parent = at.Parent,
            });

            var index = shape.Parts.Count - 1;
            foreach (var next in slot.Connections)
            {
                if (kind.Slots.ContainsKey(next) && found.Add(next))
                    queue.Enqueue((next, index));
            }
        }

        return shape.Parts.Exists(part => part.Kind == BodyRigKind.Torso) ? shape : null;
    }

    private bool IsLost(EntityUid uid, BodyRigLimbsComponent limbs, BodyPartComponent kind)
    {
        return limbs.Places.Values.Any(place => place.Socket.Type == kind.PartType && place.Socket.Side == kind.Symmetry)
               && !_body.GetBodyChildrenOfType(uid, kind.PartType, symmetry: kind.Symmetry).Any();
    }
}
