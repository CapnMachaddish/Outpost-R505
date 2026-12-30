using Content.Shared._NF.Cloning;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WalkingSound;

/// <summary>The sound a character's steps make without shoes, set from their profile. Absent means the default.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGWalkingSoundComponent : Component, ITransferredByCloning
{
    /// <summary>The picked walking sound.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<WGWalkingSoundPrototype> Sound = WGWalkingSoundRules.Default;
}
