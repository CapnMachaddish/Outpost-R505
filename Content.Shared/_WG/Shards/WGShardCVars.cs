using Robust.Shared.Configuration;

namespace Content.Shared._WG.Shards;

/// <summary>Settings of the load type that keeps zones on disk while nobody is in them.</summary>
[CVarDefs]
public sealed class WGShardCVars
{
    /// <summary>Whether this server runs zones. Off, nothing below does anything.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.shards.enabled", false, CVar.SERVERONLY);

    /// <summary>
    /// Tiles from the middle of a new zone to its edge, rounded up to a biome chunk of 8. A saved zone keeps the size it
    /// was made with.
    /// </summary>
    public static readonly CVarDef<int> HalfSize =
        CVarDef.Create("wg.shards.half_size", 72, CVar.SERVERONLY);

    /// <summary>Milliseconds of each tick that making, saving and loading zones may take together.</summary>
    public static readonly CVarDef<float> SliceMs =
        CVarDef.Create("wg.shards.slice_ms", 4f, CVar.SERVERONLY);

    /// <summary>Seconds after which a zone with nobody in it goes to disk.</summary>
    public static readonly CVarDef<float> EmptySeconds =
        CVarDef.Create("wg.shards.empty_seconds", 60f, CVar.SERVERONLY);

    /// <summary>
    /// Minutes between saves of a zone people are in, so the most a crash can cost. The zone stands still while it is
    /// saved. 0 turns these saves off.
    /// </summary>
    public static readonly CVarDef<float> BlinkMinutes =
        CVarDef.Create("wg.shards.blink_minutes", 20f, CVar.SERVERONLY);

    /// <summary>How many times likelier a gate leads to what the first person to come near it thinks of. 1 is no pull at all.</summary>
    public static readonly CVarDef<float> ThoughtPull =
        CVarDef.Create("wg.shards.thought_pull", 3f, CVar.SERVERONLY);

    /// <summary>How many files are kept for each zone. The newest is the one that counts.</summary>
    public static readonly CVarDef<int> KeepFiles =
        CVarDef.Create("wg.shards.keep_files", 5, CVar.SERVERONLY);

    /// <summary>
    /// How often a zone nobody sees is saved and loaded when the server starts, before any other zone may be. The first
    /// loads run code the server has not compiled yet and would stop everybody for up to 0.4 seconds.
    /// </summary>
    public static readonly CVarDef<int> PracticeTrips =
        CVarDef.Create("wg.shards.practice_trips", 12, CVar.SERVERONLY);

    /// <summary>The kind of zone to practise with (a wgShardKind).</summary>
    public static readonly CVarDef<string> PracticeKind =
        CVarDef.Create("wg.shards.practice_kind", "WGShardAsclepiu", CVar.SERVERONLY);
}
