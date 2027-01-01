using Content.Client._WG.CharacterPreview;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class LobbyCharacterPreviewPanel
{
    /// <summary>The character's name, the main line of the name plate.</summary>
    public RichTextLabel NameLine => Summary;

    /// <summary>The bank balance under the name.</summary>
    public Label BalanceLine => BankBalance;

    /// <summary>The company under the name.</summary>
    public RichTextLabel CompanyLine => Company;

    /// <summary>The MonoCoins under the name.</summary>
    public Label CoinsLine => MonoCoins;

    /// <summary>The shadow that holds the name plate's lines.</summary>
    public WGSoftShadow? NamePlate => Summary.Parent?.Parent as WGSoftShadow;
}
