namespace Content.Server._WG.MeridianTraits;

/// <summary>Now and then ends what someone says with a squawk.</summary>
[RegisterComponent, Access(typeof(WGSquawkAccentSystem))]
public sealed partial class WGSquawkAccentComponent : Component
{
    /// <summary>Chance for each line, 0 to 1.</summary>
    [DataField]
    public float Chance = 0.05f;
}
