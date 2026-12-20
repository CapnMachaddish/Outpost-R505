using Robust.Shared.Input;

namespace Content.Shared._WG.Guidebook;

/// <summary>The guidebook's keys, in the common input context.</summary>
[KeyFunctions]
public static class WGGuidebookKeys
{
    /// <summary>Opens the guide for the thing under the cursor, or else the item in the active hand.</summary>
    public static readonly BoundKeyFunction WGGuideHelp = "WGGuideHelp";
}
