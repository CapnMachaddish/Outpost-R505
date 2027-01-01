using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceResomi.FlutterHop;

/// <summary>Furniture low enough to flutter over. Whatever lacks this is solid to a hop, barricades and fences included.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHopOverComponent : Component;
