namespace Content.Server._WG.WolfChem.DrowsyNaps;

/// <summary>On a body asleep only because a drowsy nap put it there, so it wakes when the nap ends.</summary>
[RegisterComponent]
public sealed partial class WGDrowsyNapComponent : Component
{
    /// <summary>When a stun or knockdown that falling asleep cut off would have run out.</summary>
    [ViewVariables]
    public TimeSpan HeldUntil;
}
