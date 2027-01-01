using Content.Server.NPC.Queries.Considerations;

namespace Content.Server._WG.Numob;

/// <summary>
/// A utility consideration that scores itself, so a module adds one without a case in <c>NPCUtilitySystem</c>.
/// </summary>
public abstract partial class MobUtilityConsideration : UtilityConsideration
{
    /// <summary>The raw score, from 0 to 1, of the target for the owner, before the curve.</summary>
    public abstract float GetScore(IEntityManager entMan, EntityUid owner, EntityUid target);
}
