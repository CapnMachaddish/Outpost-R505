using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceRodentia.Nest;

/// <summary>Knows how to build a nest. The recipe is open to whoever has this.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGNestBuilderComponent : Component;
