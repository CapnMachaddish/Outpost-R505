using Content.Shared.NPC.Systems;
using Robust.Shared.Configuration;

namespace Content.Server._WG.Performance;

/// <summary>Server cvars for what NPCs spend looking around.</summary>
[CVarDefs]
public sealed class WGNpcSearchCVars
{
    /// <summary>
    /// How old the filing of faction members by square may be when an NPC searches for hostiles, in seconds: how late one
    /// that moved into range can be noticed. 0 searches everything in range each time.
    /// </summary>
    public static readonly CVarDef<float> FactionIndexSeconds =
        CVarDef.Create("wg.npc.faction_index_seconds", 0.25f, CVar.SERVERONLY);

    /// <summary>
    /// Seconds before an NPC that searched for food, puddles and the like and found nothing it wants repeats that search.
    /// Searches for hostiles are never put off. 0 searches every time it plans.
    /// </summary>
    public static readonly CVarDef<float> EmptySearchSeconds =
        CVarDef.Create("wg.npc.empty_search_seconds", 0.9f, CVar.SERVERONLY);

    /// <summary>
    /// How many times longer that wait is for an NPC with no player within <see cref="FarRange"/>. 1 treats them all alike.
    /// </summary>
    public static readonly CVarDef<float> EmptySearchFarScale =
        CVarDef.Create("wg.npc.empty_search_far_scale", 4f, CVar.SERVERONLY);

    /// <summary>How far from every player an NPC is out of anyone's sight, in metres.</summary>
    public const float FarRange = 18f;
}

/// <summary>Gives the shared faction system its server-only cvar.</summary>
public sealed partial class WGNpcSearchSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private NpcFactionSystem _factions = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGNpcSearchCVars.FactionIndexSeconds, value => _factions.WgSetIndexAge(TimeSpan.FromSeconds(value)), true);
    }
}
