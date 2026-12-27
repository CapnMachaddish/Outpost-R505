using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceSlime;

/// <summary>Food set in a slime's jelly, tinted in its colour.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGJelliedComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>The name of the slime it was made in. Server only, read out by a close look.</summary>
    [DataField]
    public string Maker = string.Empty;

    /// <summary>Client only: the sprite's colour without the jelly.</summary>
    [ViewVariables]
    public Color? Plain;
}
