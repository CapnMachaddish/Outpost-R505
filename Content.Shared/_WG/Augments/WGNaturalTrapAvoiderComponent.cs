using Robust.Shared.GameStates;

namespace Content.Shared._WG.Augments;

/// <summary>
/// Avoids floor traps by nature: mines, mousetraps and slippery floors, but not everything that asks who stepped on it, as
/// the sole sensors' <c>TrapAvoider</c> does. A separate component, so losing a fitted sole doesn't take it away.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGNaturalTrapAvoiderComponent : Component;