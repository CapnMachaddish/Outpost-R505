namespace Content.Shared._Onyx.Targeting;

public sealed partial class TargetingSnapshotComponent
{
    /// <summary>Which of several limbs in the requested zone was aimed at, from 1; 0 for any of them.</summary>
    [DataField]
    public byte Limb;
}
