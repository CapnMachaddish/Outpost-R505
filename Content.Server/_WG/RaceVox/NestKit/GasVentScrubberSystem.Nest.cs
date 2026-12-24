using Content.Server.Atmos.Piping.Unary.Components;

namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

public sealed partial class GasVentScrubberSystem
{
    /// <summary>Turns a scrubber on or off, as an air alarm does.</summary>
    public void WgSetEnabled(Entity<GasVentScrubberComponent> ent, bool enabled)
    {
        ent.Comp.Enabled = enabled;
        UpdateState(ent, ent.Comp);
    }
}
