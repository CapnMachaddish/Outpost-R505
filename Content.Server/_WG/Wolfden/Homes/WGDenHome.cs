using System.Text.Json;
using Content.Server._WG.Shapes;
using Content.Server._WG.Shards;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>Whose home a zone is and what it is like. Noted with the zone (<see cref="WGShard.Note"/>), so it goes back with its file.</summary>
public sealed record WGDenHome
{
    /// <summary>The player it belongs to.</summary>
    public Guid Owner { get; init; }

    /// <summary>The owner's name when it was last seen, for lists.</summary>
    public string OwnerName { get; init; } = "";

    /// <summary>Whether it is one for a group. Everybody has one of their own beside it.</summary>
    public bool Shared { get; init; }

    /// <summary>What it is called. A home of one's own has no name.</summary>
    public string Name { get; init; } = "";

    public WGDenDoor Door { get; init; } = WGDenDoor.Closed;

    /// <summary>What lets somebody in where the door asks for a code.</summary>
    public string Code { get; init; } = "";

    /// <summary>Who lives there beside the owner.</summary>
    public Dictionary<Guid, WGDenMember> Members { get; init; } = new();

    /// <summary>Who has asked to live there, and who was invited, with their names.</summary>
    public Dictionary<Guid, string> Asked { get; init; } = new();
    public Dictionary<Guid, string> Invited { get; init; } = new();

    /// <summary>The shape of its land (<c>wgLandShape</c>).</summary>
    public string Shape { get; init; } = "";

    /// <summary>How often the land around the core was made anew.</summary>
    public int Resets { get; init; }

    /// <summary>When that is due again. It is done when somebody comes home after that.</summary>
    public DateTime Due { get; init; }

    /// <summary>When somebody was last there.</summary>
    public DateTime Visited { get; init; }

    public string Write() => JsonSerializer.Serialize(this);

    /// <summary>Null if the zone is nobody's home, or if what was noted can't be read.</summary>
    public static WGDenHome? Read(string note)
    {
        if (note.Length == 0)
            return null;

        try
        {
            return JsonSerializer.Deserialize<WGDenHome>(note);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Somebody who lives in a home that isn't theirs.</summary>
public sealed record WGDenMember(string Name, WGDenRank Rank);

/// <summary>What is laid where the land of a shape ends. Shapes with something around them that isn't here can't be had.</summary>
[Prototype("wgDenOutside")]
public sealed partial class WGDenOutsidePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public WGLandOutside Outside;

    /// <summary>Left empty, the ground is the planet's own.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? Tile;

    /// <summary>What stands there, such as trees, and on how many of the tiles.</summary>
    [DataField]
    public List<EntProtoId> Things = new();

    [DataField]
    public float Density;
}
