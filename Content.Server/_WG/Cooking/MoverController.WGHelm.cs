using Content.Server._WG.Cooking;

namespace Content.Server.Physics.Controllers;

public sealed partial class MoverController
{
    [Dependency] private WGMealSystem _wgMeals = default!;

    /// <summary>The best Steady meal among the ship's pilots, as a thrust factor; 1 with none.</summary>
    private float WgHelmFactor(EntityUid grid)
    {
        if (!TryComp<PilotedShuttleComponent>(grid, out var piloted))
            return 1f;

        var best = 1f;
        foreach (var pilot in piloted.InputSources)
            best = Math.Max(best, _wgMeals.HelmFactor(pilot));
        return best;
    }
}
