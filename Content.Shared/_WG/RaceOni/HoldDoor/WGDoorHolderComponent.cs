namespace Content.Shared._WG.RaceOni.HoldDoor;

/// <summary>Someone strong enough to get under a fire shutter or a dead airlock and hold it up.</summary>
[RegisterComponent]
public sealed partial class WGDoorHolderComponent : Component
{
    /// <summary>How long raising a door takes.</summary>
    [DataField]
    public TimeSpan RaiseTime = TimeSpan.FromSeconds(2);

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
