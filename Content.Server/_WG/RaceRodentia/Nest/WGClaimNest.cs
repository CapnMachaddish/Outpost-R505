using Content.Shared.Construction;
using JetBrains.Annotations;

namespace Content.Server._WG.RaceRodentia.Nest;

/// <summary>Makes a nest just built its builder's own.</summary>
[UsedImplicitly, DataDefinition]
public sealed partial class WGClaimNest : IGraphAction
{
    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        if (userUid is { } user)
            entityManager.System<WGNestSystem>().Claim(uid, user);
    }
}
