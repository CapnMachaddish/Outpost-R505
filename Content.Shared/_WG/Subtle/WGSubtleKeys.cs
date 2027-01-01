using Robust.Shared.Input;

namespace Content.Shared._WG.Subtle;

/// <summary>The Subtle and AGS keys, in the common input context.</summary>
[KeyFunctions]
public static class WGSubtleKeys
{
    /// <summary>Opens a new Subtle composer.</summary>
    public static readonly BoundKeyFunction WGOpenSubtle = "WGOpenSubtle";

    /// <summary>Opens the Subtle composer on an AGS; unbound by default.</summary>
    public static readonly BoundKeyFunction WGOpenAgs = "WGOpenAgs";
}
