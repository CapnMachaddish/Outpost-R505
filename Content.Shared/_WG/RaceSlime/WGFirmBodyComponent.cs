using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceSlime;

/// <summary>
/// A see-through body that carries things inside. Those near can see them, and the owner can firm up, so that others
/// have to work their hand in.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGFirmBodyComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionFirmUp";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField, AutoNetworkedField]
    public bool Firm;

    /// <summary>How long someone else has to work to open a firm body.</summary>
    [DataField]
    public TimeSpan ReachTime = TimeSpan.FromSeconds(4);

    [DataField]
    public float SpeedModifier = 0.9f;

    /// <summary>Those who have a hand in the firm body, until they close its window.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Reached = new();
}
