using Robust.Shared.Configuration;

namespace Content.Shared._WG.Vehicles.Core;

/// <summary>Who may take a vehicle's crew seats. Replicated so the client predicts the refusal.</summary>
[CVarDefs]
public sealed class WGVehicleSeatCVars
{
    /// <summary>Whether chimeras are refused every seat that drives a vehicle or works its guns.</summary>
    public static readonly CVarDef<bool> RefuseChimeras =
        CVarDef.Create("wg.vehicle_refuse_chimeras", true, CVar.SERVER | CVar.REPLICATED);
}
