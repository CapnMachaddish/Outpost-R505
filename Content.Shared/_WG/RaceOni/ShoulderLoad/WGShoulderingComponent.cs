using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.ShoulderLoad;

/// <summary>Someone with a crate on their shoulder.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGShoulderingComponent : Component
{
    /// <summary>The container the load is held in.</summary>
    public const string ContainerId = "wg-shoulder-load";

    /// <summary>The share of their speed they keep.</summary>
    [DataField, AutoNetworkedField]
    public float Speed = 1f;

    /// <summary>What they carry. Only the server knows.</summary>
    [ViewVariables]
    public EntityUid Load;

    /// <summary>Where they last stood, which is where the load stays if they are whisked away.</summary>
    [ViewVariables]
    public EntityCoordinates Stood;

    /// <summary>When the load next costs stamina.</summary>
    [ViewVariables]
    public TimeSpan NextStrain;

    /// <summary>The tick of the last hit, and the damage that landed in it.</summary>
    [ViewVariables]
    public GameTick HitTick;

    [ViewVariables]
    public FixedPoint2 HitDamage;
}
