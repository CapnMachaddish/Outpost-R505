using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;

namespace Content.Server._WG.BodyRig;

public sealed partial class BodyRigSystem
{
    /// <summary>Fits a body that was on disk to its custom body again, without what it had lost before.</summary>
    public void WGRefit(EntityUid uid, string hash, BodyRigData rig)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return;

        var present = humanoid.BodyRigPresent;
        FitLimbs(uid, hash, rig);
        if (present == ulong.MaxValue || !TryComp<BodyRigLimbsComponent>(uid, out var limbs))
            return;

        foreach (var (limb, part) in limbs.Parts.ToList())
        {
            if ((present & 1UL << part) != 0 || TerminatingOrDeleted(limb) || !Lose((uid, limbs), limb))
                continue;

            RemoveQuietly(limb);
        }

        Lost((uid, limbs));
    }
}