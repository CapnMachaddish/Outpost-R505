using Robust.Shared.GameStates;

namespace Content.Shared._WG.Trinary;

/// <summary>A body with Trinary, the machines' radio channel, built in. The client lists the channel for its owner.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGTrinaryComponent : Component;
