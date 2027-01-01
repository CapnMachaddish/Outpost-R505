using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceGoblin.Kitbash;

/// <summary>
/// Two tools tied together. Both are really in there, in a slot each, so nothing they are or hold is copied. The end that
/// points outward does the work.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGLashedToolComponent : Component
{
    /// <summary>The slot of the first tool.</summary>
    public const string FirstSlot = "wg-lashed-first";

    /// <summary>The slot of the second tool.</summary>
    public const string SecondSlot = "wg-lashed-second";

    /// <summary>What holds the two together.</summary>
    public const string BindingContainer = "wg-lashed-binding";

    /// <summary>What a rigged tool is made of, inside that tool.</summary>
    public const string RiggedScraps = "wg-rigged-scraps";

    /// <summary>The second tool points outward, and not the first.</summary>
    [DataField, AutoNetworkedField]
    public bool Turned;

    /// <summary>The share of each tool's own speed it works at.</summary>
    [DataField]
    public float Speed = 0.9f;
}

/// <summary>Raised on a lashed tool whenever the end that points outward has been worked out anew.</summary>
[ByRefEvent]
public readonly record struct WGLashedToolChangedEvent;
