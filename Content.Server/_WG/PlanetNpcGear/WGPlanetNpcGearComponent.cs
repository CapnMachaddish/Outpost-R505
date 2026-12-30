namespace Content.Server._WG.PlanetNpcGear;

/// <summary>On an NPC dressed for the world he stands on, and the tank he breathes from there, if he needs one.</summary>
[RegisterComponent, Access(typeof(WGPlanetNpcGearSystem))]
public sealed partial class WGPlanetNpcGearComponent : Component
{
    /// <summary>The map he was dressed for; on another one he is looked at again.</summary>
    [ViewVariables]
    public EntityUid Map;

    /// <summary>Whether a player has driven him, so what he wears may be theirs: it's dropped for a suit, never deleted.</summary>
    [ViewVariables]
    public bool Played;

    /// <summary>The tank put on him, kept topped up while he wears it.</summary>
    [ViewVariables]
    public EntityUid? Tank;
}
