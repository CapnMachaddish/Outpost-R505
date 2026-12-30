namespace Content.Shared._WG.CustomMarkings;

/// <summary>
/// A custom marking's placement in each facing. A marking has one placement, which is its front's, and a number with
/// the facings that differ from it: four bits each for the back, the right and the left, 0 for the same. Where a
/// placement is stored as a number, those bits go above its lowest byte. A build from before that reads the byte alone
/// and draws every facing as the front.
/// </summary>
public static class CustomMarkingSides
{
    /// <summary>Every facing, a bit each.</summary>
    public const int All = (1 << CustomMarkingRules.Facings) - 1;

    private const int Bits = 4;
    private const int Mask = (1 << Bits) - 1;
    private const int PlacementBits = 8;

    /// <summary>The placements a facing can have of its own. Underwear is a garment, so it is one on every side.</summary>
    public static readonly CustomMarkingPlacement[] Choices =
    {
        CustomMarkingPlacement.Behind,
        CustomMarkingPlacement.Skin,
        CustomMarkingPlacement.Hands,
        CustomMarkingPlacement.Hair,
        CustomMarkingPlacement.Front,
    };

    public static bool CanVary(CustomMarkingPlacement placement)
    {
        return Array.IndexOf(Choices, placement) >= 0;
    }

    /// <summary>The placement in a facing.</summary>
    public static CustomMarkingPlacement At(CustomMarkingPlacement placement, int sides, int facing)
    {
        var own = facing <= 0 ? 0 : sides >> (facing - 1) * Bits & Mask;
        return own == 0 ? placement : (CustomMarkingPlacement) (own - 1);
    }

    /// <summary>The marking's placement and sides with one facing placed elsewhere and the others where they were.</summary>
    public static (CustomMarkingPlacement Placement, int Sides) Set(CustomMarkingPlacement placement, int sides, int facing, CustomMarkingPlacement value)
    {
        var all = Each(placement, sides);
        all[facing] = value;
        return (all[0], Of(all));
    }

    /// <summary>The usable part of the sides: none for underwear, and only placements a facing can have.</summary>
    public static int Clean(CustomMarkingPlacement placement, int sides)
    {
        if (sides == 0 || !CanVary(placement))
            return 0;

        var all = Each(placement, sides);
        for (var facing = 0; facing < all.Length; facing++)
        {
            if (!CanVary(all[facing]))
                all[facing] = placement;
        }

        return Of(all);
    }

    /// <summary>The facings drawn at each placement, as bits; the front's first.</summary>
    public static List<(CustomMarkingPlacement Placement, int Facings)> Groups(CustomMarking marking)
    {
        var groups = new List<(CustomMarkingPlacement Placement, int Facings)>();
        if (marking.Sides == 0)
        {
            groups.Add((marking.Placement, All));
            return groups;
        }

        for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
        {
            var placement = marking.PlacementAt(facing);
            var at = groups.FindIndex(group => group.Placement == placement);
            if (at < 0)
                groups.Add((placement, 1 << facing));
            else
                groups[at] = (placement, groups[at].Facings | 1 << facing);
        }

        return groups;
    }

    /// <summary>A placement and its sides as the one number they are stored as.</summary>
    public static int Pack(CustomMarkingPlacement placement, int sides)
    {
        return (int) placement | Clean(placement, sides) << PlacementBits;
    }

    /// <summary>Reads <see cref="Pack"/>'s number. The placement may be one that doesn't exist.</summary>
    public static (CustomMarkingPlacement Placement, int Sides) Unpack(int stored)
    {
        var placement = (CustomMarkingPlacement) (byte) stored;
        return (placement, Clean(placement, stored >> PlacementBits));
    }

    private static CustomMarkingPlacement[] Each(CustomMarkingPlacement placement, int sides)
    {
        var all = new CustomMarkingPlacement[CustomMarkingRules.Facings];
        for (var facing = 0; facing < all.Length; facing++)
        {
            all[facing] = At(placement, sides, facing);
        }

        return all;
    }

    private static int Of(CustomMarkingPlacement[] all)
    {
        var sides = 0;
        for (var facing = 1; facing < all.Length; facing++)
        {
            if (all[facing] != all[0])
                sides |= (int) all[facing] + 1 << (facing - 1) * Bits;
        }

        return sides;
    }
}
