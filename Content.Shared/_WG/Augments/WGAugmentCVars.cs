using Robust.Shared.Configuration;

namespace Content.Shared._WG.Augments;

/// <summary>Augment settings.</summary>
[CVarDefs]
public sealed class WGAugmentCVars
{
    /// <summary>
    /// Whether the use key deploys the implant in the arm of the active hand while that hand is empty. Replicated so the
    /// server knows each player's choice.
    /// </summary>
    public static readonly CVarDef<bool> UseKeyDeploys =
        CVarDef.Create("wg.augment.use_key_deploys", false, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);
}
