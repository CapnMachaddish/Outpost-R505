using Robust.Shared.GameStates;

namespace Content.Shared._WG.ShipAi;

/// <summary>
/// Tells an AI's player the name of the ship the AI owns, on whichever body they are in. The deed card stays in the core, where
/// the client can't look it up.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGAiOwnedShipComponent : Component
{
    /// <summary>The ship's name, with its registry suffix.</summary>
    [AutoNetworkedField, ViewVariables]
    public string Ship = string.Empty;

    public override bool SendOnlyToOwner => true;
}
