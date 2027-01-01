using Content.Server._WG.Performance;
using Content.Shared.CrewManifest;
using Robust.Shared.Timing;

namespace Content.Server.CrewManifest;

/// <summary>
/// Builds the crew manifest when a viewer asks for it, at most once a tick, instead of on every station record event.
/// </summary>
public sealed partial class CrewManifestSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;
    [Dependency] private WGJobTitleIndexSystem _wgJobTitles = default!;

    private CrewManifestEntries? _wgManifest;
    private GameTick _wgManifestTick;

    /// <summary>How many times the manifest has been built.</summary>
    public int WGBuilds { get; private set; }

    /// <summary>The manifest built this tick, or a new one if none is current.</summary>
    private CrewManifestEntries WGGetManifest()
    {
        if (_wgManifest != null && _wgManifestTick == _wgTiming.CurTick)
            return _wgManifest;

        _wgManifest = BuildCrewManifest();
        _wgManifestTick = _wgTiming.CurTick;
        WGBuilds++;
        return _wgManifest;
    }

    /// <summary>Drops the built manifest, so the next viewer sees the change.</summary>
    public void WGInvalidateManifest()
    {
        _wgManifest = null;
    }
}
