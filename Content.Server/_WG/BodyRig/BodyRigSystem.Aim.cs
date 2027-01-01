using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;
using Content.Shared._WG.Wolfmed.Targeting;
using Content.Shared.Body.Part;

namespace Content.Server._WG.BodyRig;

// What aiming at a custom body goes by: every limb it was made with, and the zones each is hit in.
public sealed partial class BodyRigSystem
{
    [Dependency] private WoundTargetResolver _targets = default!;

    private static readonly (BodyRigSide Side, TargetBodyPart Limb, TargetBodyPart End, BodyRigAbility Work)[] Work =
    {
        (BodyRigSide.Left, TargetBodyPart.LeftArm, TargetBodyPart.LeftHand, BodyRigAbility.Holds),
        (BodyRigSide.Right, TargetBodyPart.RightArm, TargetBodyPart.RightHand, BodyRigAbility.Holds),
        (BodyRigSide.Left, TargetBodyPart.LeftLeg, TargetBodyPart.LeftFoot, BodyRigAbility.Moves),
        (BodyRigSide.Right, TargetBodyPart.RightLeg, TargetBodyPart.RightFoot, BodyRigAbility.Moves),
    };

    /// <summary>Notes the limbs of a body just fitted, while all of them are on it.</summary>
    private void NoteAim(Entity<BodyRigLimbsComponent> ent)
    {
        if (ent.Comp.Body is not { } rig)
            return;

        var limbs = new SortedDictionary<int, (BodyPartComponent Part, TargetBodyPart Zone)>();
        var zones = default(TargetBodyPart);
        foreach (var part in ent.Comp.Places.Keys)
        {
            if (!TryComp<BodyPartComponent>(ent.Comp.Shows[part], out var limb)
                || limb.PartType == BodyPartType.Head
                || _targets.GetZone(limb) is not { } zone)
            {
                continue;
            }

            limbs[part] = (limb, zone);
            zones |= zone;
        }

        var places = EnsureComp<WGLimbPlacesComponent>(ent);
        places.Places = new List<WGLimbPlace>();
        foreach (var (index, (limb, own)) in limbs)
        {
            var hit = own;
            foreach (var (side, zone, end, work) in Work)
            {
                if (!BodyRigRules.Can(rig.Parts[index], work) || !IsOn(limb, rig.Parts[index].Side, side) || (zones & zone) != 0)
                    continue;

                // With no arm of that side its hands are hit instead, and with no hand either whatever holds things.
                hit |= zone;
                if ((zones & end) == 0)
                    hit |= end;
            }

            places.Places.Add(new WGLimbPlace(index, ent.Comp.Places[index].On, Name(ent.Comp.Shows[index]), own, hit));
        }

        places.HidesHead = BodyRigRules.Count(rig, BodyRigKind.Head) == 0;
        places.Handless = BodyRigRules.Count(rig, BodyRigAbility.Holds) == 0;
        Dirty(ent, places);
    }

    /// <summary>Whether a limb is on a side; one in the middle is on both, unless it was made one of either's limbs.</summary>
    private static bool IsOn(BodyPartComponent limb, BodyRigSide drawn, BodyRigSide side)
    {
        return limb.Symmetry switch
        {
            BodyPartSymmetry.Left => side == BodyRigSide.Left,
            BodyPartSymmetry.Right => side == BodyRigSide.Right,
            _ => drawn == BodyRigSide.Middle || drawn == side,
        };
    }
}
