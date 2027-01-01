using Content.Shared._WG.RaceShadekin.SnuffLamp;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceShadekin.SnuffLamp;

/// <summary>Stores up time in the dark, and spends it to put a lamp out for a while.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGSnuffLampComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionSnuffLamp";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public int MaxCharges = 3;

    /// <summary>Time in darkness that makes one charge.</summary>
    [DataField]
    public TimeSpan ChargeTime = TimeSpan.FromMinutes(1);

    /// <summary>Time in annoying or brighter light that takes one charge.</summary>
    [DataField]
    public TimeSpan DrainTime = TimeSpan.FromSeconds(30);

    /// <summary>How long the hand stays on the lamp.</summary>
    [DataField]
    public TimeSpan TouchTime = TimeSpan.FromSeconds(2);

    /// <summary>How long the lamp stays out.</summary>
    [DataField]
    public TimeSpan OutTime = TimeSpan.FromSeconds(45);

    [DataField]
    public SoundSpecifier Crackle = new SoundCollectionSpecifier("sparks");

    /// <summary>
    /// The lamps it works on: plain wall lamps, by their exact prototype. Many signs, floor and landing lights are built
    /// on these, so a parent isn't enough.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> Lamps = new()
    {
        "Poweredlight",
        "PoweredlightEmpty",
        "PoweredlightLED",
        "PoweredlightExterior",
        "PoweredlightSodium",
        "PoweredlightCyan",
        "PoweredlightBlue",
        "PoweredlightPink",
        "PoweredlightOrange",
        "PoweredlightRed",
        "PoweredlightGreen",
        "PoweredlightBlack",
        "PoweredSmallLight",
        "PoweredSmallLightEmpty",
        "PoweredLEDSmallLight",
        "PoweredDimSmallLight",
        "PoweredWarmSmallLight",
        "N14LightSmall",
        "N14LightSmallEmpty",
        "AuroraLightSkrell",
        "AuroraLightVoidtamer",
        "GoonLightIncandescentSmall",
        "NebulaWallSconce",
    };

    /// <summary>Time in the dark stored so far. A charge is a whole <see cref="ChargeTime"/> of it.</summary>
    [ViewVariables]
    public TimeSpan Stored;

    /// <summary>The lamp put out last, which has to be lit again before the next.</summary>
    [ViewVariables]
    public EntityUid? Lamp;

    [ViewVariables, AutoPausedField]
    public TimeSpan NextUpdate;
}
