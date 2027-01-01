using Content.Server._WG.Augments;

namespace Content.Server._WG.CyborgModules;

/// <summary>
/// On a cyborg a character spawned as, or the brain of a ship's AI, and then on the cyborg that got the character's modules.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(WGCyborgModuleSystem))]
public sealed partial class WGCyborgModulesComponent : Component
{
    /// <summary>The character playing it.</summary>
    [ViewVariables]
    public WGAugmentOwner Character;
}
