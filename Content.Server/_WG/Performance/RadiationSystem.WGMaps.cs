using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Server.Radiation.Systems;

public sealed partial class RadiationSystem
{
    /// <summary>This pass's sources by the map they are on.</summary>
    private readonly Dictionary<MapId, List<SourceData>> _wgSourcesByMap = new();
    private readonly List<SourceData> _wgNoSources = new();

    private void WGGroupSources()
    {
        _wgSourcesByMap.Clear();
        foreach (var source in _sources)
        {
            _wgSourcesByMap.GetOrNew(source.Transform.MapID).Add(source);
        }
    }

    private List<SourceData> WGSourcesOn(MapId map)
    {
        return _wgSourcesByMap.TryGetValue(map, out var sources) ? sources : _wgNoSources;
    }
}
