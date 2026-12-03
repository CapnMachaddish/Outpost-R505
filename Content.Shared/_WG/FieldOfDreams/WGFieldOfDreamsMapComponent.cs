using Robust.Shared.GameStates;

namespace Content.Shared._WG.FieldOfDreams;

/// <summary>The map the Field of Dreams is on. A client standing on it sees the world drawn as the Field draws it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGFieldOfDreamsMapComponent : Component
{
    /// <summary>The Field's repeat, in tiles: whoever walks this far is back where they began, and so is its mist.</summary>
    public const int SpanX = 48;
    public const int SpanY = 42;
}
