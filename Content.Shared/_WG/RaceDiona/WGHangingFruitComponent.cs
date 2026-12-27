using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceDiona;

/// <summary>Ripe fruit in a Diona's branches, for all to see. It is there for as long as there is any to pick, and no copy of the body has it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGHangingFruitComponent : Component
{
    /// <summary>The fruit whose own sprite is drawn.</summary>
    [DataField, AutoNetworkedField]
    public EntProtoId Fruit;

    [DataField, AutoNetworkedField]
    public int Count;
}
