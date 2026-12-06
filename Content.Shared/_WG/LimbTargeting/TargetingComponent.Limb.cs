using Robust.Shared.GameStates;

namespace Content.Shared._Shitmed.Targeting;

public sealed partial class TargetingComponent
{
    /// <summary>Which of several limbs in the targeted zone is aimed at, from 1; 0 for any of them.</summary>
    [ViewVariables, AutoNetworkedField]
    public byte Limb;
}
