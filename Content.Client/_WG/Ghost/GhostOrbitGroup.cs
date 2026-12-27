using Content.Shared._WG.Ghost;

namespace Content.Client._WG.Ghost;

/// <summary>One row's identity across updates. Two events about one target are two rows, told apart by their titles.</summary>
public readonly record struct GhostOrbitRowKey(NetEntity Entity, string? Event)
{
    public static GhostOrbitRowKey Of(GhostOrbitTarget target)
    {
        return new GhostOrbitRowKey(target.Entity, target.Category == GhostOrbitCategory.Interest ? target.EventKey ?? target.Name : null);
    }
}

/// <summary>A section of the ghost menu: its header, and its rows in order.</summary>
public sealed class GhostOrbitGroup(string key, string title)
{
    public const string Events = "events";
    public const string Pinned = "pinned";
    public const string Ghosts = "ghosts";
    public const string Npcs = "npcs";

    /// <summary>What the key of a section of the Places tab starts with.</summary>
    public const string Section = "section:";

    /// <summary>Tells the group apart from the others across updates, for folding and for keeping its rows.</summary>
    public readonly string Key = key;
    public readonly string Title = title;
    public readonly List<GhostOrbitTarget> Rows = new();

    /// <summary>The faction's tag and colour, for a ship or a faction.</summary>
    public string? Tag;
    public Color? TagColor;

    /// <summary>The colour of its kind, for a group that is no company's.</summary>
    public WGGhostHue Hue;

    /// <summary>Whether it starts folded.</summary>
    public bool Folded;

    /// <summary>How many the header counts: people for a ship or site, else rows.</summary>
    public int Count;

    /// <summary>A line under the header while the group is open, such as how many more there are than its rows.</summary>
    public string? Note;

    /// <summary>What the header's button warps to, or invalid for none.</summary>
    public NetEntity Jump;

    /// <summary>The owner on a ship's deed, and who that is in the list, if anybody.</summary>
    public string? OwnerName;
    public string? OwnerUsername;
    public NetEntity Owner;

    /// <summary>The owner is one of the rows, so the header needs no line of its own for them.</summary>
    public bool OwnerAboard;

    /// <summary>Where the owner is when they are not aboard.</summary>
    public string? OwnerWhere;

    /// <summary>Where the group is, to sort it by.</summary>
    public string Place = string.Empty;
    public int PlaceOrder;

    /// <summary>Metres from where the ghost was when the list was last measured, or null on another map.</summary>
    public float? Distance;
}
