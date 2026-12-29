using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server.Medical.SuitSensors;

/// <summary>Sensors built into a cyborg: what they send on and who they say they belong to.</summary>
public sealed partial class SuitSensorSystem
{
    private static readonly ProtoId<DeviceFrequencyPrototype> WgSensorFrequency = "SuitSensor";
    private static readonly ProtoId<JobPrototype> WgCyborgJob = "Borg";

    /// <summary>
    /// The frequency a sensor reports on, or null if it can't. A cyborg's device already talks to the robotics console
    /// on its own frequency, so built-in sensors always use the suit sensors' one.
    /// </summary>
    private uint? WgFrequency(SuitSensorComponent sensor, DeviceNetworkComponent device)
    {
        return sensor.WGBuiltIn ? _proto.Index(WgSensorFrequency).Frequency : device.TransmitFrequency;
    }

    private (string Name, string Job, string Icon) WgCyborgIdentity(EntityUid cyborg)
    {
        var job = _proto.Index(WgCyborgJob);
        return (Name(cyborg), job.LocalizedName, job.Icon);
    }
}
