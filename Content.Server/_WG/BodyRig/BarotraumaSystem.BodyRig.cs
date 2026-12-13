using Content.Server.Atmos.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class BarotraumaSystem
{
    /// <summary>Works out again what a body resists, once other slots have nothing to wear on.</summary>
    public void WgRefresh(EntityUid uid)
    {
        if (TryComp<BarotraumaComponent>(uid, out var barotrauma))
            UpdateCachedResistances(uid, barotrauma);
    }
}
