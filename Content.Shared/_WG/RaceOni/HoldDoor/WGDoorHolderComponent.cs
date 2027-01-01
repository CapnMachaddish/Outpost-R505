namespace Content.Shared._WG.RaceOni.HoldDoor;

/// <summary>Someone strong enough to hold up a fire shutter and to pry an airlock open with bare hands.</summary>
[RegisterComponent]
public sealed partial class WGDoorHolderComponent : Component
{
    /// <summary>How long raising a fire shutter takes.</summary>
    [DataField]
    public TimeSpan RaiseTime = TimeSpan.FromSeconds(2);

    /// <summary>How long prying an airlock without power takes.</summary>
    [DataField]
    public TimeSpan PryTime = TimeSpan.FromSeconds(1);

    /// <summary>How long prying an airlock with power takes: as long as with the jaws of life.</summary>
    [DataField]
    public TimeSpan PoweredPryTime = TimeSpan.FromSeconds(9);

    /// <summary>Stamina holding a door costs each second.</summary>
    [DataField]
    public float Stamina = 3f;

    /// <summary>The wait after letting go before the next door.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(20);

    /// <summary>When they can hold a door again.</summary>
    [ViewVariables]
    public TimeSpan Ready;
}
