using Content.Shared._CE.ZLevels.Core.Components;

namespace Content.Server._CE.ZLevels.Core;

public sealed partial class CEZLevelsSystem
{
    /// <summary>
    /// Hands a transit map whose lead grid is gone to the heaviest grid still on it, such as a piece broken off or a ship
    /// docked to it. False when no grid is left.
    /// </summary>
    private bool WgTryAdoptTransit(Entity<CEZTransitMapComponent> transit)
    {
        EntityUid? heir = null;
        var heaviest = float.MinValue;

        foreach (var grid in CollectGridsOnMap(transit))
        {
            if (TerminatingOrDeleted(grid) || EntityManager.IsQueuedForDeletion(grid))
                continue;

            var mass = _physQuery.TryComp(grid, out var body) ? body.FixturesMass : 0f;

            if (mass <= heaviest)
                continue;

            heaviest = mass;
            heir = grid;
        }

        if (heir == null)
            return false;

        transit.Comp.PrimaryGrid = heir;
        Dirty(transit);
        return true;
    }
}
