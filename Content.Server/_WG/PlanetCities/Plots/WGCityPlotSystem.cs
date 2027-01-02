using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Performance;
using Content.Shared.Maps;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.PlanetCities.Plots;

/// <summary>The buildings there are to make a city of. They are read once, when somebody asks for them first.</summary>
public sealed partial class WGCityPlotSystem : EntitySystem
{
    /// <summary>Plots cut from Crocus stay beside the map they come from.</summary>
    public static readonly ResPath[] Roots = { new("/Maps/_WG/PlanetCities/Plots"), new("/Maps/_Mono/Crocus/Plots") };

    private const string GroundFloor = "_ground";

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _resources = default!;

    private Task<List<WGCityPlot>>? _plots;

    /// <summary>The ground floors of all plots, always in the same order. Done once it can be used.</summary>
    public Task<List<WGCityPlot>> Ground()
    {
        if (_plots is not { IsFaulted: false })
            _plots = Task.Run(ReadAll);

        return _plots;
    }

    private async Task<List<WGCityPlot>> ReadAll()
    {
        var plots = new List<WGCityPlot>();
        var paths = Roots.SelectMany(root => _resources.ContentFindFiles(root))
            .Where(path => path.Extension == "yml" && path.FilenameWithoutExtension.EndsWith(GroundFloor, StringComparison.Ordinal))
            .OrderBy(path => path.ToString(), StringComparer.Ordinal);
        foreach (var path in paths)
        {
            if (await WGGridFileReader.ReadAsync(_resources, path) is not { } data)
                throw new InvalidOperationException($"{path} could not be read.");

            var plot = WGCityPlot.Read(path, data);

            // A prototype that has gone since is missing from the building, and no more.
            plot.Things.RemoveAll(thing => !_proto.HasIndex<EntityPrototype>(thing.Id));
            for (var i = 0; i < plot.Floor.Count; i++)
            {
                var tile = plot.Floor[i];
                plot.Floor[i] = tile with { Turns = _proto.TryIndex<ContentTileDefinition>(tile.Id, out var definition) && definition.AllowRotationMirror };
            }

            plots.Add(plot);
        }

        return plots;
    }
}
