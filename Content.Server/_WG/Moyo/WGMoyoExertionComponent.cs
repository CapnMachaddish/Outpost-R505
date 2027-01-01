namespace Content.Server._WG.Moyo;

/// <summary>
/// The banked fire: a deep-core opened wide makes heat the body then has to lose. A running Moyo sheds it as steam
/// off its mucus and pays in water; cold air takes it for nothing; and where the heat cannot leave (an insulating
/// suit, air hotter than the skin, a Parched body) it stays in the body. Driven by WGMoyoExertionSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoExertionComponent : Component
{
    /// <summary>Thirst a second a running body spends to stay cool. Walking, drifting and being carried cost nothing.</summary>
    [DataField]
    public float ThirstPerSecond = 0.3f;

    /// <summary>Air at or under this temperature, in kelvin, takes the heat of running for nothing.</summary>
    [DataField]
    public float FreeBelow = 283.15f;

    /// <summary>Joules a second the body gains while it runs and cannot shed the heat.</summary>
    // The regulator has about 1500 J/s to spare in open air, so less than that would never show.
    [DataField]
    public float SprintWatts = 3000f;

    /// <summary>Share of the heat that has to get through what the body wears for it to count as shed.</summary>
    [DataField]
    public float OpenShare = 0.5f;

    /// <summary>Whether the body was exerting itself at the last tick.</summary>
    [ViewVariables]
    public bool Exerting;
}
