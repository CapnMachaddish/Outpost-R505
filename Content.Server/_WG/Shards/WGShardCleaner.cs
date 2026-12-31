using System.Linq;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._WG.Shards;

/// <summary>
/// Makes a file from an older build fit this one. The engine refuses a whole file for one thing the game no longer has;
/// here only that thing is lost, and what it held is set down where it stood. Touches no game state, so it may run on any
/// thread.
/// </summary>
/// <param name="migrations">Old prototype ids and their new ones, as in migration.yml. An empty new id means removed.</param>
/// <param name="tileAliases">Old tile ids and their new ones.</param>
public sealed class WGShardCleaner(
    IPrototypeManager proto,
    ITileDefinitionManager tiles,
    IComponentFactory components,
    IReadOnlyList<MappingDataNode> migrations,
    IReadOnlyDictionary<string, string> tileAliases)
{
    /// <summary>What lies where a floor was that the game no longer has.</summary>
    private const string SpareTile = "Plating";

    /// <summary>What was left out, by name, and how often.</summary>
    public readonly SortedDictionary<string, int> LeftOut = new(StringComparer.Ordinal);

    public void Clean(MappingDataNode file)
    {
        CleanTiles(file.Get<MappingDataNode>("tilemap"));

        var gone = new Dictionary<string, (string Parent, string Pos)>();
        var kept = new SequenceDataNode();
        foreach (var group in file.Get<SequenceDataNode>("entities").Cast<MappingDataNode>())
        {
            var id = group.Get<ValueDataNode>("proto").Value;
            var now = Migrate(id);
            if (now == "" || proto.HasIndex<EntityPrototype>(now))
            {
                if (now != id)
                    group["proto"] = new ValueDataNode(now);
                kept.Add(group);
                continue;
            }

            foreach (var thing in Things(group))
            {
                var place = Part(thing, "Transform");
                gone[thing.Get<ValueDataNode>("uid").Value] = (Text(place, "parent", "invalid"), Text(place, "pos", "0,0"));
                Count(id);
            }
        }

        file["entities"] = kept;
        foreach (var thing in kept.Cast<MappingDataNode>().SelectMany(Things))
        {
            CleanParts(thing);
            if (gone.Count == 0)
                continue;

            SetDown(thing, gone);
            LetGo(thing, gone);
        }
    }

    /// <summary>The id a prototype goes by today. One that was removed but still exists stays what it is.</summary>
    private string Migrate(string id)
    {
        // Renamed more than once since the file was written, perhaps.
        for (var step = 0; step < 8 && id != "" && !proto.HasIndex<EntityPrototype>(id); step++)
        {
            ValueDataNode? now = null;
            if (!migrations.Any(file => file.TryGet(id, out now)) || now == null || now.IsNull || now.Value == "")
                break;

            id = now.Value;
        }

        return id;
    }

    private void CleanTiles(MappingDataNode names)
    {
        foreach (var (number, node) in names.ToList())
        {
            var id = ((ValueDataNode) node).Value;
            if (tileAliases.TryGetValue(id, out var now) || tiles.TryGetDefinition(id, out _))
            {
                if (now != null)
                    names[number] = new ValueDataNode(now);
                continue;
            }

            names[number] = new ValueDataNode(SpareTile);
            Count($"tile {id}");
        }
    }

    /// <summary>Takes out components that no longer exist.</summary>
    private void CleanParts(MappingDataNode thing)
    {
        if (thing.TryGet<SequenceDataNode>("components", out var parts))
        {
            for (var i = parts.Count - 1; i >= 0; i--)
            {
                var name = Text((MappingDataNode) parts[i], "type", "");
                if (components.TryGetRegistration(name, out _))
                    continue;

                parts.RemoveAt(i);
                Count($"component {name}");
            }
        }

        if (!thing.TryGet<SequenceDataNode>("missingComponents", out var missing))
            return;

        for (var i = missing.Count - 1; i >= 0; i--)
        {
            if (!components.TryGetRegistration(((ValueDataNode) missing[i]).Value, out _))
                missing.RemoveAt(i);
        }
    }

    /// <summary>Puts what a missing thing held where that thing stood.</summary>
    private static void SetDown(MappingDataNode thing, Dictionary<string, (string Parent, string Pos)> gone)
    {
        if (Part(thing, "Transform") is not { } place || !gone.TryGetValue(Text(place, "parent", "invalid"), out var spot))
            return;

        while (gone.TryGetValue(spot.Parent, out var above))
        {
            spot = above;
        }

        place["parent"] = new ValueDataNode(spot.Parent);
        place["pos"] = new ValueDataNode(spot.Pos);

        // Things in a container touch nothing. Out in the open they would fall through the world.
        Part(thing, "Physics")?.Remove("canCollide");
    }

    /// <summary>Strikes missing things from the containers that held them.</summary>
    private static void LetGo(MappingDataNode thing, Dictionary<string, (string Parent, string Pos)> gone)
    {
        if (Part(thing, "ContainerContainer") is not { } manager || !manager.TryGet<MappingDataNode>("containers", out var containers))
            return;

        foreach (var (_, node) in containers)
        {
            if (node is not MappingDataNode container)
                continue;

            if (gone.ContainsKey(Text(container, "ent", "")))
                container["ent"] = ValueDataNode.Null();

            if (!container.TryGet<SequenceDataNode>("ents", out var held))
                continue;

            for (var i = held.Count - 1; i >= 0; i--)
            {
                if (gone.ContainsKey(((ValueDataNode) held[i]).Value))
                    held.RemoveAt(i);
            }
        }
    }

    private void Count(string name)
    {
        LeftOut[name] = LeftOut.GetValueOrDefault(name) + 1;
    }

    private static IEnumerable<MappingDataNode> Things(MappingDataNode group)
    {
        return group.Get<SequenceDataNode>("entities").Cast<MappingDataNode>();
    }

    /// <summary>The saved data of one component of a thing, or null.</summary>
    public static MappingDataNode? Part(MappingDataNode thing, string name)
    {
        return thing.TryGet<SequenceDataNode>("components", out var parts)
            ? parts.Cast<MappingDataNode>().FirstOrDefault(part => Text(part, "type", "") == name)
            : null;
    }

    private static string Text(MappingDataNode? node, string key, string otherwise)
    {
        return node != null && node.TryGet<ValueDataNode>(key, out var value) ? value.Value : otherwise;
    }
}
