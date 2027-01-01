using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>Score targets on the assigned grid, or the current grid if unassigned.</summary>
public sealed partial class WGTargetOnHomeGridCon : MobUtilityConsideration
{
    public override float GetScore(IEntityManager entMan, EntityUid owner, EntityUid target)
    {
        var home = entMan.System<WGCrewSystem>().HomeGrid(owner) ?? entMan.GetComponent<TransformComponent>(owner).GridUid;
        return home != null && entMan.GetComponent<TransformComponent>(target).GridUid == home ? 1f : 0f;
    }
}
