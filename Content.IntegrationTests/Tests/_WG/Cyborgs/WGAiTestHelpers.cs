#nullable enable
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Shared set-up for the AI tests.</summary>
public static class WGAiTestHelpers
{
    /// <summary>Spawns an AI core, bolts it down and returns the AI in it.</summary>
    public static EntityUid SpawnAi(IEntityManager entMan, EntityCoordinates coords, string proto = "PlayerStationAiVessel")
    {
        var core = entMan.SpawnAttachedTo(proto, coords);
        var xform = entMan.GetComponent<TransformComponent>(core);
        if (!xform.Anchored)
            entMan.System<SharedTransformSystem>().AnchorEntity((core, xform));

        Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out var brain),
            "The core spawned empty.");
        return brain;
    }
}
