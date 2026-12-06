using Content.Shared._WG.CustomMarkings;

namespace Content.Client._WG.CustomMarkings.UI;

/// <summary>What marking placements are called.</summary>
public static class CustomMarkingPlacementNames
{
    /// <summary>The Fluent id of a placement's name; with "-hint" and "-short" added, of what it means.</summary>
    public static string Name(CustomMarkingPlacement placement)
    {
        return $"wg-custom-marking-placement-{placement.ToString().ToLowerInvariant()}";
    }
}
