using Content.Shared.Medical.SuitSensor;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.SuitSensors;

/// <summary>What a player's suit sensors are set to when they spawn.</summary>
[CVarDefs]
public sealed class WGSuitSensorCVars
{
    /// <summary>The <see cref="AtSpawn"/> value that leaves the uniform as it was made, which is random for most.</summary>
    public const int AsMade = -1;

    /// <summary>
    /// The <see cref="SuitSensorMode"/> a player's uniform spawns in, or <see cref="AsMade"/>. Replicated, so the server
    /// reads each player's choice.
    /// </summary>
    public static readonly CVarDef<int> AtSpawn =
        CVarDef.Create("wg.suit_sensors.at_spawn", AsMade, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>The mode a setting asks for. Null for <see cref="AsMade"/> and for any value that isn't on offer.</summary>
    public static SuitSensorMode? ModeFor(int setting)
    {
        return setting switch
        {
            (int) SuitSensorMode.SensorOff => SuitSensorMode.SensorOff,
            (int) SuitSensorMode.SensorVitals => SuitSensorMode.SensorVitals,
            (int) SuitSensorMode.SensorCords => SuitSensorMode.SensorCords,
            _ => null,
        };
    }
}
