using Content.Shared._WG.Billiards;
using Content.Shared.Construction;
using JetBrains.Annotations;

namespace Content.Server._WG.Billiards;

/// <summary>A table built by hand comes with an empty cue rack, so rebuilding one can't mint cues.</summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class WGEmptyCueRack : IGraphAction
{
    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        if (!entityManager.TryGetComponent(uid, out WGBilliardsCueRackComponent? rack))
            return;

        rack.Cues = 0;
        entityManager.Dirty(uid, rack);
    }
}

/// <summary>Drops a table's racked cues before it is taken apart without becoming another entity.</summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class WGDropRackedCues : IGraphAction
{
    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        if (entityManager.TryGetComponent(uid, out WGBilliardsCueRackComponent? rack))
            entityManager.System<BilliardsCueRackSystem>().DropCues((uid, rack));
    }
}
