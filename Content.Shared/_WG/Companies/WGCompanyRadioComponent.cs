using Robust.Shared.GameStates;

namespace Content.Shared._WG.Companies;

/// <summary>
/// Marks a body that speaks on its company's channels, for the player's own channel list, and tracks which radio parts they
/// added to it, so only those are removed.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCompanyRadioComponent : Component
{
    /// <summary>The channel of every member.</summary>
    public const string Channel = "WGCompany";

    /// <summary>The channel of ranks with the Command radio permission.</summary>
    public const string CommandChannel = "WGCompanyCommand";

    /// <summary>Whether the member's rank opens the command channel. The server checks the rank itself on every line.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Command;

    /// <summary>Nobody else learns who is in a company or its command.</summary>
    public override bool SendOnlyToOwner => true;

    public bool AddedTransmitter;
    public bool AddedReceiver;
    public bool AddedActive;
}
