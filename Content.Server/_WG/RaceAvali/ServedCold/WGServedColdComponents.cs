namespace Content.Server._WG.RaceAvali.ServedCold;

/// <summary>A dish that takes a chill in a fridge, in a freezer, on snow or in freezing air, and slowly loses it elsewhere.</summary>
[RegisterComponent, Access(typeof(WGServedColdSystem))]
public sealed partial class WGServedColdComponent : Component
{
    /// <summary>Seconds of cold it takes to chill the dish.</summary>
    [DataField]
    public float ChillSeconds = 60f;

    /// <summary>Seconds a chilled dish stays chilled out of the cold.</summary>
    [DataField]
    public float KeepSeconds = 180f;

    /// <summary>Seconds it has stood in the cold this time.</summary>
    [DataField]
    public float InCold;

    /// <summary>Seconds of chill left, 0 for a dish that isn't chilled.</summary>
    [DataField]
    public float ChillLeft;

    /// <summary>Who is eating it, from the last bite: the food's own events name whoever holds the fork instead.</summary>
    [ViewVariables]
    public EntityUid? Eater;
}

/// <summary>A body that a chilled dish suits: it cools to where its blood recovers. Everyone else gets brain freeze.</summary>
[RegisterComponent, Access(typeof(WGServedColdSystem))]
public sealed partial class WGColdDinerComponent : Component
{
    /// <summary>
    /// The temperature the body keeps itself at while the meal lasts, in kelvin. A warm room pushes it up to 2.5 K over
    /// this between two updates, and the blood needs 259.15 K or less. The cold slows an Avali from 250 K.
    /// </summary>
    [DataField]
    public float BodyTemperature = 256.15f;

    /// <summary>
    /// Kelvin a second the meal takes off on top of the body's own cooling, which an ordinary room uses up.
    /// </summary>
    [DataField]
    public float CoolPerSecond = 2.5f;

    /// <summary>A body hotter than this gets no cooling from the meal, so it is no help in a fire.</summary>
    [DataField]
    public float GiveUpAbove = 285f;

    [DataField]
    public float Minutes = 5f;
}

/// <summary>A diner under a chilled meal, with the temperature its body goes back to afterwards.</summary>
[RegisterComponent, Access(typeof(WGServedColdSystem))]
public sealed partial class WGChilledComponent : Component
{
    [DataField]
    public float NormalTemperature;
}
