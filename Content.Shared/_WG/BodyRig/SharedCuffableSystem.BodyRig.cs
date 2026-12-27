using Content.Shared._WG.RaceDiona;
using Content.Shared.Cuffs.Components;
using Content.Shared.Humanoid;

namespace Content.Shared.Cuffs;

public abstract partial class SharedCuffableSystem
{
    /// <summary>Whether one pair of cuffs binds all hands, as it does on a custom body, which can have any number, and on a Diona with a third.</summary>
    private bool WgBindsAll(EntityUid uid)
    {
        return CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig != null || HasComp<WGBranchHandComponent>(uid);
    }

    /// <summary>How many hands the cuffs on someone bind.</summary>
    private int WgBoundHands(EntityUid uid, CuffableComponent cuffable)
    {
        return cuffable.CuffedHandCount > 0 && WgBindsAll(uid) ? int.MaxValue : cuffable.CuffedHandCount;
    }

    /// <summary>How many hands the cuffs on someone need to stay on: a pair that binds all holds on to the last one.</summary>
    private int WgNeededHands(EntityUid uid, CuffableComponent cuffable)
    {
        return WgBindsAll(uid) ? Math.Min(cuffable.CuffedHandCount, 1) : cuffable.CuffedHandCount;
    }
}
