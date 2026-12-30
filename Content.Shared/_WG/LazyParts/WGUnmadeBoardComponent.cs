using Robust.Shared.GameStates;

namespace Content.Shared._WG.LazyParts;

/// <summary>
/// The electronics or computer board of this entity were never made: its "board" container is empty, and holds what its
/// container fill or computer component lists as soon as something asks. Clients read a door's access off it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGUnmadeBoardComponent : Component;
