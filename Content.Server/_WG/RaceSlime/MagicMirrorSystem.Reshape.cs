namespace Content.Server.MagicMirror;

public sealed partial class MagicMirrorSystem
{
    /// <summary>Whether a hat or hood is in the way of someone's hair, by the mirror's own rule.</summary>
    public bool IsHairCovered(EntityUid target) => CheckHeadSlotOrClothes(target, target);
}
