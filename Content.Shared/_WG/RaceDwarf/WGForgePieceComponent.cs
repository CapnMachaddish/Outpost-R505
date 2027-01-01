using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceDwarf;

/// <summary>
/// Hot metal on a forge. It glows brightest at <see cref="PeakAt"/>, which is when the hammer should fall. The server keeps
/// the score; the client only draws the glow.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGForgePieceComponent : Component
{
    /// <summary>When the metal glows brightest.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan PeakAt;

    /// <summary>Whether it has been struck since it last cooled.</summary>
    [DataField, AutoNetworkedField]
    public bool Struck;

    [ViewVariables]
    public EntityUid Smith;

    [ViewVariables]
    public EntityUid Forge;

    [ViewVariables]
    public ProtoId<WGForgeGoodPrototype>? Good;

    /// <summary>Blows due so far, and how many of them fell on time.</summary>
    [ViewVariables]
    public int Blows;

    [ViewVariables]
    public int Hits;
}
