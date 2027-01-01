namespace Content.Server._WG.Numob;

/// <summary>How far a mob keeps from a hostile and looks for cover, for each class of gun it holds.</summary>
[RegisterComponent]
public sealed partial class MobEngageRangeComponent : Component
{
    // Min values are scaled by MobKeepDistanceComponent.Distance / 3 to give the distance the mob backs off to.

    /// <summary>Back-off distance with a close gun.</summary>
    [DataField]
    public float CloseMin = 1.5f;

    /// <summary>How far out from the hostile the mob looks for cover with a close gun.</summary>
    [DataField]
    public float CloseBand = 4f;

    /// <summary>Back-off distance with a medium gun.</summary>
    [DataField]
    public float MediumMin = 3f;

    /// <summary>How far out from the hostile the mob looks for cover with a medium gun.</summary>
    [DataField]
    public float MediumBand = 6f;

    /// <summary>Back-off distance with a long gun.</summary>
    [DataField]
    public float LongMin = 5f;

    /// <summary>How far out from the hostile the mob looks for cover with a long gun.</summary>
    [DataField]
    public float LongBand = 9f;

    /// <summary>Back-off distance with an explosive gun, which also never fires at a target closer than this.</summary>
    [DataField]
    public float ExplosiveMin = 5f;

    /// <summary>How far out from the hostile the mob looks for cover with an explosive gun.</summary>
    [DataField]
    public float ExplosiveBand = 8f;
}

/// <summary>How close a gun is meant to be used.</summary>
public enum MobGunClass : byte
{
    None,
    Close,
    Medium,
    Long,
    Explosive,
}
