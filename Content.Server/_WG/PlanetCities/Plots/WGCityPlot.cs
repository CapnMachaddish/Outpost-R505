using System.Linq;
using System.Numerics;
using Content.Shared._WG.MappingTools;
using Robust.Shared.Map;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.Server._WG.PlanetCities.Plots;

/// <summary>A tile of a plot: its definition by name, and how it is laid.</summary>
public readonly record struct WGCityPlotTile(Vector2i At, string Id, byte Flags, byte Variant, byte RotationMirroring)
{
    /// <summary>Whether its picture has a direction, such as the edge of a pavement, so that it turns with the building.</summary>
    public bool Turns { get; init; }

    /// <summary>The same tile somewhere else, after so many quarter turns to the left.</summary>
    public WGCityPlotTile Turned(Vector2i at, int quarters)
    {
        // The helper counts turns to the right.
        return this with { At = at, RotationMirroring = Turns ? MappingToolsMath.RotateTileState(RotationMirroring, -quarters) : RotationMirroring };
    }
}

/// <summary>Something that stands in a plot, by its prototype.</summary>
public readonly record struct WGCityPlotThing(string Id, Vector2 At, Angle Turn);

public readonly record struct WGCityPlotDecal(string Id, Vector2 At, Angle Turn, Color Color, int ZIndex, bool Cleanable);

/// <summary>
/// The ground floor of a building from <c>Maps/.../Plots</c>, read without loading it as a map, so that it can be turned and
/// put down thing by thing. Of each thing only the prototype, the place and the rotation are kept.
/// </summary>
public sealed class WGCityPlot
{
    private const int RoofChunk = 8;
    private const int DefaultChunk = 16;

    /// <summary>Marks for whoever puts a plot down, which mean nothing after that.</summary>
    private const string Marker = "WGCity";
    private const string FrontDoor = "WGCityFrontDoor";

    public string Name { get; private init; } = "";

    /// <summary>What kind of building it is: the folder it is in.</summary>
    public string District { get; private init; } = "";

    /// <summary>It stands on the tiles from 0,0 up to this.</summary>
    public Vector2i Size { get; private init; }

    /// <summary>How many quarter turns to the left it has made. Without any its street is in the south.</summary>
    public int Turns { get; private init; }

    public List<WGCityPlotTile> Floor { get; private init; } = new();
    public HashSet<Vector2i> Roofed { get; private init; } = new();
    public List<WGCityPlotThing> Things { get; private init; } = new();
    public List<WGCityPlotDecal> Decals { get; private init; } = new();
    public List<Vector2i> FrontDoors { get; private init; } = new();

    /// <summary>The direction from its front doors to the street.</summary>
    public Vector2i Front => Turns switch { 0 => new(0, -1), 1 => new(1, 0), 2 => new(0, 1), _ => new(-1, 0) };

    /// <summary>The same building, turned to the left.</summary>
    public WGCityPlot Turned(int quarters)
    {
        quarters = ((quarters % 4) + 4) % 4;
        if (quarters == 0)
            return this;

        var turn = Angle.FromDegrees(90 * quarters);
        return new WGCityPlot
        {
            Name = Name,
            District = District,
            Size = quarters % 2 == 0 ? Size : new Vector2i(Size.Y, Size.X),
            Turns = (Turns + quarters) % 4,
            Floor = Floor.ConvertAll(tile => tile.Turned(Turn(tile.At, quarters), quarters)),
            Roofed = Roofed.Select(tile => Turn(tile, quarters)).ToHashSet(),
            Things = Things.ConvertAll(thing => thing with { At = Turn(thing.At, quarters), Turn = (thing.Turn + turn).Reduced() }),
            // A decal is placed by the corner of its tile.
            Decals = Decals.ConvertAll(decal => decal with { At = Turn(decal.At + Half, quarters) - Half, Turn = (decal.Turn + turn).Reduced() }),
            FrontDoors = FrontDoors.ConvertAll(tile => Turn(tile, quarters)),
        };
    }

    private static readonly Vector2 Half = new(0.5f, 0.5f);

    private Vector2i Turn(Vector2i tile, int quarters) => Turn(tile + Half, quarters).Floored();

    private Vector2 Turn(Vector2 at, int quarters) => quarters switch
    {
        1 => new Vector2(Size.Y - at.Y, at.X),
        2 => new Vector2(Size.X - at.X, Size.Y - at.Y),
        _ => new Vector2(at.Y, Size.X - at.X),
    };

    /// <summary>Reads a plot out of its map file. Touches nothing else, so it can run on any thread.</summary>
    /// <exception cref="InvalidOperationException">The file isn't a single grid.</exception>
    public static WGCityPlot Read(ResPath path, MappingDataNode data)
    {
        if (!data.TryGet<SequenceDataNode>("grids", out var grids) || grids.Count != 1)
            throw new InvalidOperationException($"{path} is not a single grid.");

        var root = ((ValueDataNode) grids[0]).Value;
        var names = data.Get<MappingDataNode>("tilemap").ToDictionary(tile => Parse.Int32(tile.Key), tile => ((ValueDataNode) tile.Value).Value);
        var floor = new List<WGCityPlotTile>();
        var roofed = new HashSet<Vector2i>();
        var things = new List<WGCityPlotThing>();
        var decals = new List<WGCityPlotDecal>();
        var doors = new List<Vector2i>();
        foreach (var group in data.Get<SequenceDataNode>("entities").Cast<MappingDataNode>())
        {
            var proto = group.Get<ValueDataNode>("proto").Value;
            foreach (var entity in group.Get<SequenceDataNode>("entities").Cast<MappingDataNode>())
            {
                var components = entity.Get<SequenceDataNode>("components").Cast<MappingDataNode>().ToDictionary(comp => comp.Get<ValueDataNode>("type").Value);
                if (entity.Get<ValueDataNode>("uid").Value == root)
                {
                    ReadFloor(components["MapGrid"], names, floor);
                    if (components.TryGetValue("Roof", out var roof))
                        ReadRoof(roof, roofed);
                    if (components.TryGetValue("DecalGrid", out var grid))
                        ReadDecals(grid, decals);
                    continue;
                }

                // What is inside of something else comes with that.
                var place = components["Transform"];
                if (place.Get<ValueDataNode>("parent").Value != root)
                    continue;

                var at = place.TryGet<ValueDataNode>("pos", out var pos) ? ReadVector(pos.Value) : Vector2.Zero;
                if (proto == FrontDoor)
                    doors.Add(at.Floored());
                if (proto.StartsWith(Marker, StringComparison.Ordinal))
                    continue;

                var turn = place.TryGet<ValueDataNode>("rot", out var rot) ? ReadAngle(rot.Value) : Angle.Zero;
                things.Add(new WGCityPlotThing(proto, at, turn));
            }
        }

        if (floor.Count == 0)
            throw new InvalidOperationException($"{path} has no floor.");

        var least = new Vector2i(floor.Min(tile => tile.At.X), floor.Min(tile => tile.At.Y));
        var most = new Vector2i(floor.Max(tile => tile.At.X), floor.Max(tile => tile.At.Y));
        return new WGCityPlot
        {
            Name = path.FilenameWithoutExtension,
            District = path.Directory.Filename,
            Size = most - least + Vector2i.One,
            Floor = floor.ConvertAll(tile => tile with { At = tile.At - least }),
            Roofed = roofed.Select(tile => tile - least).ToHashSet(),
            Things = things.ConvertAll(thing => thing with { At = thing.At - least }),
            Decals = decals.ConvertAll(decal => decal with { At = decal.At - least }),
            FrontDoors = doors.ConvertAll(tile => tile - least),
        };
    }

    private static void ReadFloor(MappingDataNode grid, Dictionary<int, string> names, List<WGCityPlotTile> floor)
    {
        foreach (var chunk in grid.Get<MappingDataNode>("chunks").Values.Cast<MappingDataNode>())
        {
            var version = Parse.Int32(chunk.Get<ValueDataNode>("version").Value);
            if (version != 7)
                throw new InvalidOperationException($"Floors of version {version} can't be read.");

            // A number of four bytes, then flags, variant and rotation with a byte each, row by row.
            const int stride = 7;
            var bytes = Convert.FromBase64String(chunk.Get<ValueDataNode>("tiles").Value);
            var origin = ReadVector(chunk.Get<ValueDataNode>("ind").Value).Floored() * DefaultChunk;
            for (var i = 0; i * stride < bytes.Length; i++)
            {
                var tile = bytes.AsSpan(i * stride, stride);
                var name = names[BitConverter.ToInt32(tile)];
                if (name != "Space")
                    floor.Add(new WGCityPlotTile(origin + new Vector2i(i % DefaultChunk, i / DefaultChunk), name, tile[4], tile[5], tile[6]));
            }
        }
    }

    private static void ReadRoof(MappingDataNode roof, HashSet<Vector2i> roofed)
    {
        if (!roof.TryGet<MappingDataNode>("data", out var chunks))
            return;

        foreach (var (key, value) in chunks)
        {
            var origin = ReadVector(key).Floored() * RoofChunk;
            var bits = ulong.Parse(((ValueDataNode) value).Value);
            for (var i = 0; i < RoofChunk * RoofChunk; i++)
            {
                if ((bits & 1ul << i) != 0)
                    roofed.Add(origin + new Vector2i(i % RoofChunk, i / RoofChunk));
            }
        }
    }

    private static void ReadDecals(MappingDataNode grid, List<WGCityPlotDecal> decals)
    {
        if (!grid.TryGet<MappingDataNode>("chunkCollection", out var collection) || !collection.TryGet<SequenceDataNode>("nodes", out var nodes))
            return;

        foreach (var entry in nodes.Cast<MappingDataNode>())
        {
            var node = entry.Get<MappingDataNode>("node");
            var turn = node.TryGet<ValueDataNode>("angle", out var angle) ? ReadAngle(angle.Value) : Angle.Zero;
            var color = node.TryGet<ValueDataNode>("color", out var tint) ? Color.FromHex(tint.Value) : Color.White;
            var z = node.TryGet<ValueDataNode>("zIndex", out var index) ? Parse.Int32(index.Value) : 0;
            var cleanable = node.TryGet<ValueDataNode>("cleanable", out var clean) && bool.Parse(clean.Value);
            foreach (var at in entry.Get<MappingDataNode>("decals").Values.Cast<ValueDataNode>())
            {
                decals.Add(new WGCityPlotDecal(node.Get<ValueDataNode>("id").Value, ReadVector(at.Value), turn, color, z, cleanable));
            }
        }
    }

    private static Vector2 ReadVector(string text)
    {
        var xy = text.Split(',');
        return new Vector2(Parse.Float(xy[0]), Parse.Float(xy[1]));
    }

    private static Angle ReadAngle(string text) => new(Parse.Double(text.Replace("rad", string.Empty).Trim()));
}
