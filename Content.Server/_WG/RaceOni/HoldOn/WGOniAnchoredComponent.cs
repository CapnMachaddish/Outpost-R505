using Robust.Shared.Map;

namespace Content.Server._WG.RaceOni.HoldOn;

/// <summary>An Oni with a grip on the deck, and whoever hangs on to them.</summary>
[RegisterComponent]
public sealed partial class WGOniAnchoredComponent : Component
{
    /// <summary>Those who hang on. Each of them knows it too, and either side can end it alone.</summary>
    [ViewVariables]
    public List<EntityUid> Clinging = new();

    /// <summary>Where they took hold. Moved off it, they have lost their grip.</summary>
    [ViewVariables]
    public EntityCoordinates Spot;

    /// <summary>Until when the last crash is paid for.</summary>
    [ViewVariables]
    public TimeSpan CrashPaid;

    /// <summary>Until when the rushing air is paid for.</summary>
    [ViewVariables]
    public TimeSpan WindPaid;
}

/// <summary>Someone hanging on to an Oni.</summary>
[RegisterComponent]
public sealed partial class WGOniClingingComponent : Component
{
    [ViewVariables]
    public EntityUid Host;
}

/// <summary>What pulls at people on a deck.</summary>
public enum WGShipJolt : byte
{
    /// <summary>A bump too light to knock anyone down, which costs nothing.</summary>
    Bump,

    /// <summary>A crash, a jump or a hard landing.</summary>
    Crash,

    /// <summary>Air rushing out.</summary>
    Wind,
}
