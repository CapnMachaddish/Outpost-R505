using Robust.Shared.GameStates;

namespace Content.Shared._WG.Wolfmed.Consciousness;

/// <summary>
/// A Downed body this mob is pulling can't struggle out of its grip (<see cref="WolfmedGrabResistSystem"/>).
/// Xenonids and chimera fleshbeasts carry it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WolfmedInescapableGripComponent : Component;
