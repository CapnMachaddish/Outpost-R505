using Robust.Shared.Map;

namespace Content.Client.Mining;

public sealed partial class MiningOverlay
{
    /// <summary>Collects the ore round a ping. False when the grid the ping was on is gone or not known here.</summary>
    public bool WGFindOre(EntityCoordinates ping, float range)
    {
        _viewableEnts.Clear();
        if (!ping.IsValid(_entityManager))
            return false;

        _lookup.GetEntitiesInRange(ping, range, _viewableEnts);
        return true;
    }
}
