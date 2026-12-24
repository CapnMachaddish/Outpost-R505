using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceChitinid;

/// <summary>A shell a Chitinid climbed out of: how to draw it. It is a thing, with nothing of a body in it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGEmptyShellComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>Whether it has the female head and torso.</summary>
    [DataField, AutoNetworkedField]
    public bool Female;

    /// <summary>The one who climbed out, who can walk off without breaking it. Server only.</summary>
    [ViewVariables]
    public EntityUid? Maker;
}
