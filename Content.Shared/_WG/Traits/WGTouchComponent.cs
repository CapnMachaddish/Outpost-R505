using Robust.Shared.GameStates;

namespace Content.Shared._WG.Traits;

/// <summary>How a character takes a friendly pat, from the Pettable and Touch Averse traits, in place of its species' lines.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGTouchComponent : Component
{
    /// <summary>What the one reaching out reads.</summary>
    [DataField(required: true), AutoNetworkedField]
    public LocId UserMessage;

    /// <summary>What everyone else reads.</summary>
    [DataField(required: true), AutoNetworkedField]
    public LocId OthersMessage;

    /// <summary>The character steps away, so nothing touches them.</summary>
    [DataField, AutoNetworkedField]
    public bool Averse;
}
