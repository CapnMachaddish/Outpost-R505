using Robust.Shared.GameStates;

namespace Content.Shared._WG.Wolfmed.Wounds;

/// <summary>A part rebuilt around a frame: it takes a machine's wounds, and what is inside it is still flesh.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WolfmedPlatedPartComponent : Component;
