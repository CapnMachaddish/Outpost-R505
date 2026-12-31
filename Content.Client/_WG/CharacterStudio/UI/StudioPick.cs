namespace Content.Client._WG.CharacterStudio.UI;

public enum StudioPickKind : byte
{
    /// <summary>The body as a whole, custom or the species' own.</summary>
    Body,

    /// <summary>One part of a custom body, by index.</summary>
    Part,

    /// <summary>A marking, by key.</summary>
    Marking,
}

/// <summary>What is picked in the layer list, and so what the canvas and the inspector work on.</summary>
public readonly record struct StudioPick(StudioPickKind Kind, int Id = 0)
{
    public static readonly StudioPick Body = new(StudioPickKind.Body);

    public static StudioPick Part(int index)
    {
        return new StudioPick(StudioPickKind.Part, index);
    }

    public static StudioPick Marking(int key)
    {
        return new StudioPick(StudioPickKind.Marking, key);
    }
}

/// <summary>What the cursor does on the canvas.</summary>
public enum StudioMode : byte
{
    /// <summary>Draws on the picked layer.</summary>
    Draw,

    /// <summary>Moves the picked layer's art.</summary>
    Arrange,

    /// <summary>Says which limb wears which part of each garment.</summary>
    Clothing,

    /// <summary>Moves where clothing, hair and held items sit.</summary>
    Anchors,

    /// <summary>Moves the human frame on a large canvas.</summary>
    Frame,

    /// <summary>Picks organs and the parts they go in.</summary>
    Organs,

    /// <summary>Changes nothing, where there is nothing to change or the room is only for looking.</summary>
    Look,
}
