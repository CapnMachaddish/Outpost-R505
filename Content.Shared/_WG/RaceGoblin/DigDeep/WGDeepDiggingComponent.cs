using Content.Shared.DoAfter;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceGoblin.DigDeep;

/// <summary>Head first in a bin. There is nothing to see in there.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGDeepDiggingComponent : Component
{
    /// <summary>The dig itself. Server only.</summary>
    [ViewVariables]
    public DoAfterId? Dig;

    /// <summary>When the bin is heard next. Server only.</summary>
    [ViewVariables]
    public TimeSpan NextSound;
}
