namespace Content.Server._WG.Wolfmed.Life;

/// <summary>The Faint of Heart trait: the heart stops once pain has kept the body down for too long.</summary>
[RegisterComponent, Access(typeof(WolfmedFaintHeartSystem))]
public sealed partial class WolfmedFaintHeartComponent : Component
{
    /// <summary>Seconds down with pain, without a break, that stop the heart.</summary>
    [DataField]
    public float StopAfter = 15f;

    /// <summary>Seconds down with pain before the patient is warned.</summary>
    [DataField]
    public float WarnAfter = 4f;

    /// <summary>Seconds pain has kept the body down so far.</summary>
    [ViewVariables]
    public float PainSeconds;
}
