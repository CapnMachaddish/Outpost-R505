using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.Movement;

/// <summary>Innate magboots: the xeno walks on any grid that supports gravity even with the gravity off.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGXenoGripComponent : Component;
