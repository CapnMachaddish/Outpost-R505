using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.Server._WG.Performance;

/// <summary>
/// Reads and parses a grid file on the thread pool, then loads it on the main thread, so a tick pays for the entities
/// and not the YAML. <c>MapLoaderSystem.TryLoadGrid</c> does both on the main thread at once.
/// </summary>
public static class WGGridFileReader
{
    /// <summary>
    /// Reads and parses a map file off the main thread; null if it is missing or isn't one document. With
    /// <paramref name="takeGrid"/> a whole map's file comes back as its one grid's (<see cref="TakeGrid"/>).
    /// </summary>
    public static Task<MappingDataNode?> ReadAsync(IResourceManager resources, ResPath path, bool takeGrid = false)
    {
        var rooted = path.ToRootedPath();
        return Task.Run(() =>
        {
            var data = Read(resources, rooted);
            if (takeGrid && data != null)
                TakeGrid(data);

            return data;
        });
    }

    /// <summary>
    /// Reads and parses a map file of one grid off the main thread, as two files: the map with nothing on it, and the
    /// grid. Null if it is missing or holds anything else; see <see cref="SplitMap"/>.
    /// </summary>
    public static Task<(MappingDataNode Map, MappingDataNode Grid)?> ReadMapAsync(IResourceManager resources, ResPath path)
    {
        var rooted = path.ToRootedPath();
        return Task.Run(() => Read(resources, rooted) is { } data ? SplitMap(data) : null);
    }

    private static MappingDataNode? Read(IResourceManager resources, ResPath rooted)
    {
        TextReader reader;
        if (resources.UserData.Exists(rooted))
            reader = resources.UserData.OpenText(rooted);
        else if (resources.TryContentFileRead(rooted, out var stream))
            reader = new StreamReader(stream);
        else
            return null;

        using (reader)
        {
            var documents = DataNodeParser.ParseYamlStream(reader).ToArray();
            return documents.Length == 1 ? (MappingDataNode?) documents[0].Root : null;
        }
    }

    /// <summary>
    /// Splits a map file into the map with nothing on it and its one grid as a grid file (<see cref="TakeGrid"/>). Null
    /// unless the grid is all there is on the map. The data is used up either way.
    /// </summary>
    public static (MappingDataNode Map, MappingDataNode Grid)? SplitMap(MappingDataNode data)
    {
        if (!data.TryGet<SequenceDataNode>("maps", out var maps) || maps.Count != 1 || maps[0] is not ValueDataNode mapId
            || data.TryGet<SequenceDataNode>("nullspace", out var loose) && loose.Count > 0
            || !data.TryGet<SequenceDataNode>("entities", out var groups))
            return null;

        MappingDataNode? map = null;
        foreach (var node in groups)
        {
            if (node is not MappingDataNode group || !group.TryGet<SequenceDataNode>("entities", out var entities)
                || entities.OfType<MappingDataNode>().FirstOrDefault(entity => entity.TryGet<ValueDataNode>("uid", out var uid) && uid.Value == mapId.Value) is not { } found)
                continue;

            var mapGroup = new MappingDataNode();
            foreach (var (key, value) in group)
            {
                mapGroup.Add(key, key == "entities" ? new SequenceDataNode(new List<DataNode> { found.Copy() }) : value.Copy());
            }

            map = new MappingDataNode();
            foreach (var (key, value) in data)
            {
                map.Add(key, key switch
                {
                    "grids" => new SequenceDataNode(),
                    "entities" => new SequenceDataNode(new List<DataNode> { mapGroup }),
                    _ => value.Copy(),
                });
            }

            break;
        }

        if (map == null)
            return null;

        try
        {
            TakeGrid(data);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        return (map, data);
    }

    /// <summary>
    /// Makes the data of a whole map's file into that of the one grid on it, to be loaded like any grid. Throws if the
    /// map holds more than that grid.
    /// </summary>
    public static void TakeGrid(MappingDataNode data)
    {
        var maps = data.Get<SequenceDataNode>("maps");
        var grids = data.Get<SequenceDataNode>("grids");
        if (maps.Count != 1 || grids.Count != 1 || data.Get<SequenceDataNode>("orphans").Count != 0)
            throw new InvalidDataException($"The file holds {maps.Count} maps and {grids.Count} grids, not one of each.");

        var map = maps.Cast<ValueDataNode>(0).Value;
        var grid = grids.Cast<ValueDataNode>(0).Value;
        foreach (var group in data.Get<SequenceDataNode>("entities"))
        {
            var entities = ((MappingDataNode) group).Get<SequenceDataNode>("entities");
            for (var i = entities.Count - 1; i >= 0; i--)
            {
                var entity = entities.Cast<MappingDataNode>(i);
                var uid = entity.Get<ValueDataNode>("uid").Value;
                if (uid == map)
                    entities.RemoveAt(i);
                else if (entity.TryGet<SequenceDataNode>("components", out var components))
                    ForgetMap(uid, components);
            }
        }

        data["maps"] = new SequenceDataNode();
        data["orphans"] = new SequenceDataNode(grid);
        data.Get<MappingDataNode>("meta")["category"] = new ValueDataNode(nameof(FileCategory.Grid));
        return;

        void ForgetMap(string uid, SequenceDataNode components)
        {
            foreach (var component in components)
            {
                if (component is not MappingDataNode node || !node.TryGet<ValueDataNode>("type", out var type))
                    continue;

                switch (type.Value)
                {
                    case "Transform" when node.TryGet<ValueDataNode>("parent", out var parent) && parent.Value == map:
                        if (uid != grid)
                            throw new InvalidDataException($"Entity {uid} of the file stands on its map, beside the grid.");

                        node["parent"] = new ValueDataNode("invalid");
                        break;
                    // The nuclear disk's own note of its map and grid, which it takes afresh as it starts.
                    case "SpecialRespawn":
                        node.Remove("stationMap");
                        break;
                }
            }
        }
    }

    /// <summary>Reads and parses saved YAML text off the main thread; null if it isn't one document.</summary>
    public static Task<MappingDataNode?> ParseAsync(Func<TextReader> open)
    {
        return Task.Run(() =>
        {
            using var reader = open();
            var documents = DataNodeParser.ParseYamlStream(reader).ToArray();
            return documents.Length == 1 ? (MappingDataNode?) documents[0].Root : null;
        });
    }

    /// <summary>Loads a parsed single-grid file onto a map, as <c>TryLoadGrid</c> loads the file itself.</summary>
    public static bool TryLoad(MapLoaderSystem loader, MappingDataNode data, ResPath path, MapId map,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid, System.Numerics.Vector2 offset = default)
    {
        return TryLoad(loader, data, path.ToString(), map, out grid, offset);
    }

    /// <summary>Loads parsed single-grid data onto a map; <paramref name="source"/> names it in errors.</summary>
    public static bool TryLoad(MapLoaderSystem loader, MappingDataNode data, string source, MapId map,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid, System.Numerics.Vector2 offset = default)
    {
        return TryLoad(loader, data, source, map, out grid, out _, offset);
    }

    /// <summary>Loads parsed single-grid data onto a map and says how many entities it made.</summary>
    public static bool TryLoad(MapLoaderSystem loader, MappingDataNode data, string source, MapId map,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid, out int entities, System.Numerics.Vector2 offset = default,
        Angle rotation = default)
    {
        grid = null;
        entities = 0;
        var options = new MapLoadOptions { MergeMap = map, Offset = offset, Rotation = rotation, ExpectedCategory = FileCategory.Grid };
        if (!loader.TryLoadGeneric(data, source, out var result, options))
            return false;

        if (result.Grids.Count != 1)
        {
            loader.Delete(result);
            return false;
        }

        grid = result.Grids.Single();
        entities = result.Entities.Count;
        return true;
    }
}
