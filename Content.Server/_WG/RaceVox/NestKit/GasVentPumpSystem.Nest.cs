using Content.Server.Atmos.Piping.Unary.Components;

namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

public sealed partial class GasVentPumpSystem
{
    /// <summary>Turns a vent on or off, as an air alarm does.</summary>
    public void WgSetEnabled(Entity<GasVentPumpComponent> ent, bool enabled)
    {
        ent.Comp.Enabled = enabled;
        UpdateState(ent, ent.Comp);
    }
}
