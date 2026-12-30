namespace Content.Server.Medical.SuitSensors;

public sealed partial class SuitSensorComponent
{
    /// <summary>Whether the sensors are part of the body that carries them, such as a cyborg's, and not something worn.</summary>
    [DataField("wgBuiltIn")]
    public bool WGBuiltIn;
}
