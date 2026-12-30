using Robust.Shared.GameStates;

namespace Content.Shared._Shitmed.Targeting;

public sealed partial class TargetingComponent
{
    /// <summary>Which of several limbs in the targeted zone is aimed at, from 1; 0 for any of them.</summary>
    [ViewVariables, AutoNetworkedField]
    public byte Limb;

    /// <summary>
    /// Whether hits on this body land on its own limbs. Off for one that has none and only aims, such as a cyborg: it
    /// takes hits whole and shows no limb status.
    /// </summary>
    [DataField]
    public bool TakesLimbHits = true;
}
