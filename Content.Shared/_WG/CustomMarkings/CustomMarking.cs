using Robust.Shared.Serialization;

namespace Content.Shared._WG.CustomMarkings;

/// <summary>Where a custom marking is drawn on a body.</summary>
[Serializable, NetSerializable]
public enum CustomMarkingPlacement : byte
{
    /// <summary>Behind the whole body: tails, wings and anything else seen past its edges.</summary>
    Behind,

    /// <summary>On the body, under underwear and clothing.</summary>
    Skin,

    /// <summary>Over the hands and feet, which draw above the uniform, and under gloves and shoes.</summary>
    Hands,

    /// <summary>Over the hair, under hats and masks.</summary>
    Hair,

    /// <summary>Over clothing.</summary>
    Front,

    /// <summary>On the underwear top layer, under outer clothing.</summary>
    UndergarmentTop,

    /// <summary>On the underwear bottom layer, under outer clothing.</summary>
    UndergarmentBottom,

    /// <summary>Socks or stockings worn under shoes.</summary>
    UndergarmentSocks,
}

/// <summary>A custom marking a character wears: which art, and where it is drawn.</summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct CustomMarking
{
    /// <summary>Hash of the art's pixels, the id the server stores it under.</summary>
    public string Hash = string.Empty;

    /// <summary>Where it is drawn, seen from the front and from every side that has no placement of its own.</summary>
    public CustomMarkingPlacement Placement;

    /// <summary>The placements of the other facings that differ, as <see cref="CustomMarkingSides"/> has them.</summary>
    public int Sides;

    public CustomMarking(string hash, CustomMarkingPlacement placement, int sides = 0)
    {
        Hash = hash;
        Placement = placement;
        Sides = sides;
    }

    /// <summary>Where it is drawn in a facing.</summary>
    public CustomMarkingPlacement PlacementAt(int facing)
    {
        return CustomMarkingSides.At(Placement, Sides, facing);
    }
}

/// <summary>
/// One saved marking in a player's library. <see cref="Slot"/> is the character slot it is offered to, or null for
/// every character.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct CustomMarkingEntry(
    int Id,
    string Name,
    string Hash,
    CustomMarkingPlacement Placement,
    int? Slot = null,
    int Sides = 0)
{
    /// <summary>What a character wears of it.</summary>
    public CustomMarking ToWorn()
    {
        return new CustomMarking(Hash, Placement, Sides);
    }

    /// <summary>Whether the character in a slot is offered this marking. A character not saved yet gets the shared ones.</summary>
    public bool OfferedTo(int? slot)
    {
        return Slot == null || Slot == slot;
    }
}
