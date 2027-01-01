using Robust.Shared.GameStates;

namespace Content.Shared._WG.BioAugments;

/// <summary>Visible Chimera anatomy, independent of the host's private serum and mutation list.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class WGChimeraAppearanceComponent : Component
{
    /// <summary>One for veins, two for chitin, three for pulsing back growths.</summary>
    [AutoNetworkedField] public byte Tier;
    [AutoNetworkedField] public bool LeftArm;
    [AutoNetworkedField] public bool RightArm;
}
