namespace Content.Server._WG.RaceReptilian;

/// <summary>A body whose speech drags and whose eyes blink slowly once it is properly cold.</summary>
[RegisterComponent, Access(typeof(WGColdBloodedSystem))]
public sealed partial class WGColdBloodedComponent : Component
{
    /// <summary>Body temperature in kelvin at and under which the cold shows. Matches the woozy stage in reptilian.yml.</summary>
    [DataField]
    public float ShowsBelow = 290f;
}
