using Content.Server.Worldgen.Components.Debris;

namespace Content.Server.Worldgen.Systems.Debris;

public sealed partial class DebrisFeaturePlacerSystem
{
    /// <summary>Has a chunk load without laying out debris, for one that already did and came out empty.</summary>
    public void WGLeaveEmpty(EntityUid chunk)
    {
        if (TryComp<DebrisFeaturePlacerControllerComponent>(chunk, out var placer))
            placer.DoSpawns = false;
    }
}
