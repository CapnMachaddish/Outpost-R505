using Content.Server.NPC.Queries.Considerations;

namespace Content.Server._WG.Xenonids.Wild;

/// <summary>1 unless the target is nested; scored in NPCUtilitySystem so wild xenos leave their hosts alone.</summary>
public sealed partial class WGTargetNotNestedCon : UtilityConsideration;
