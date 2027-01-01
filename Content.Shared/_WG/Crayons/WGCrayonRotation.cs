using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Crayons;

/// <summary>A crayon that has been turned, and how far. One without it draws upright.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCrayonRotationComponent : Component
{
    [DataField, AutoNetworkedField]
    public Angle Rotation;
}

/// <summary>Sets the rotation a crayon draws at.</summary>
[Serializable, NetSerializable]
public sealed class WGCrayonRotateMessage(Angle rotation) : BoundUserInterfaceMessage
{
    public readonly Angle Rotation = rotation;
}
