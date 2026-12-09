using Content.Shared.Construction;
using JetBrains.Annotations;

namespace Content.Server._WG.PlanetComms;

/// <summary>Construction action on a wrecked transceiver's repair: tells the world its comms are back, and who did it.</summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class WGTransceiverRepaired : IGraphAction
{
    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        entityManager.System<WGPlanetCommsSystem>().Repaired(uid, userUid);
    }
}
