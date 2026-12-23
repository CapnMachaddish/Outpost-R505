using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceReptilian;

/// <summary>Colours an item's grey art like the lizard it came off.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGSkinTintComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;
}
