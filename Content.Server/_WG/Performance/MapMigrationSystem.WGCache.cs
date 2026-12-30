using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Server.Maps;

/// <summary>
/// Keeps the parsed migration files. Every grid and map load asks for them, and parsing them each time took about 7 ms
/// on the main thread: 13% of loading a bought ship and 25% of an encounter's hull.
/// </summary>
public sealed partial class MapMigrationSystem
{
    private List<MappingDataNode>? _wgMigrations;

    /// <summary>How many times the migration files have been read, for tests.</summary>
    public int WGReads { get; private set; }

    /// <summary>The parsed migration files, read the first time they are asked for. Only read from the result.</summary>
    private bool WGTryGetMigrations([NotNullWhen(true)] out List<MappingDataNode>? mappings)
    {
        if (_wgMigrations == null)
        {
            WGReads++;
            TryReadFiles(out _wgMigrations);
        }

        mappings = _wgMigrations;
        return mappings != null;
    }

    /// <summary>Reads the files again on the next load, so one edited on a running development server counts.</summary>
    private void WGForgetMigrations(PrototypesReloadedEventArgs args)
    {
        _wgMigrations = null;
    }
}
