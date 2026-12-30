using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceDiona;

/// <summary>A nymph, or something with nymphs in it, that has the colour of the Diona they are part of.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGNymphColourComponent : Component
{
    /// <summary>The bark the nymph's pictures were drawn in, which is a Diona's default skin.</summary>
    public static readonly Color Drawn = Color.FromHex("#cdb369");

    /// <summary>The skin of the Diona as the nymph left it.</summary>
    [DataField, AutoNetworkedField]
    public Color Bark = Drawn;

    /// <summary>What a nymph's picture is multiplied by to have that bark. It can be above one.</summary>
    [ViewVariables]
    public Color Tint => new(Bark.R / Drawn.R, Bark.G / Drawn.G, Bark.B / Drawn.B);
}
