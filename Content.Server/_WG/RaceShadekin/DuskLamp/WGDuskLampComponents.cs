using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceShadekin.DuskLamp;

/// <summary>A bulb whose light is easy on a Shadekin: a fixture with it is a dim corner to one, wherever the light reaches.</summary>
[RegisterComponent]
public sealed partial class WGDuskBulbComponent : Component
{
    /// <summary>The light exposure it counts as. More of these lamps, or other lamps beside them, don't add to it.</summary>
    [DataField]
    public float Exposure = 1f;
}

/// <summary>An empty dusk bulb. Someone with the right blood fills it from their own veins.</summary>
[RegisterComponent, Access(typeof(WGDuskLampSystem))]
public sealed partial class WGDuskBlankComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Result;

    [DataField]
    public ProtoId<ReagentPrototype> Blood = "DarkBlood";

    [DataField]
    public FixedPoint2 Amount = 10;

    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(4);

    /// <summary>The share of their blood someone needs to have to give any.</summary>
    [DataField]
    public float MinBlood = 0.8f;
}
