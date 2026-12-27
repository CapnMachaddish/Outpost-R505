using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceProtogen.Ramstick;

/// <summary>A snack made of memory chips. Only a stomach that takes it gets it down.</summary>
[RegisterComponent, Access(typeof(WGRamstickSystem))]
public sealed partial class WGRamstickComponent : Component
{
    [DataField]
    public WGRamstickFlavour Flavour;

    /// <summary>What it does to the teeth of anyone else who bites it.</summary>
    [DataField]
    public DamageSpecifier ToothDamage = new() { DamageDict = { ["Blunt"] = 2 } };
}

/// <summary>What a ramstick does to a Protogen for a while. All of it is for show.</summary>
public enum WGRamstickFlavour : byte
{
    /// <summary>The visor drifts through every colour.</summary>
    Shimmer,

    /// <summary>A chime with each thing said.</summary>
    Hum,

    /// <summary>The visor flickers.</summary>
    Sparks,
}

/// <summary>A body that shows what flavour of ramstick it ate last, and gets hiccups from too many.</summary>
[RegisterComponent, Access(typeof(WGRamstickSystem))]
public sealed partial class WGRamstickEaterComponent : Component
{
    [DataField]
    public TimeSpan EffectTime = TimeSpan.FromMinutes(3);

    /// <summary>More than this many within the window bring on hiccups.</summary>
    [DataField]
    public int Most = 2;

    [DataField]
    public TimeSpan Window = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan HiccupTime = TimeSpan.FromMinutes(1);

    [DataField]
    public TimeSpan HiccupEvery = TimeSpan.FromSeconds(9);

    [DataField]
    public SoundSpecifier Hiccup = new SoundPathSpecifier("/Audio/Machines/quickbeep.ogg", AudioParams.Default.WithVolume(-8f).WithVariation(0.15f));

    /// <summary>The least time between two chimes.</summary>
    [DataField]
    public TimeSpan HumEvery = TimeSpan.FromSeconds(4);

    [DataField]
    public SoundSpecifier Hum = new SoundPathSpecifier("/Audio/Machines/chime.ogg", AudioParams.Default.WithVolume(-12f).WithVariation(0.2f));

    /// <summary>Drawn over someone who bites into a spark.</summary>
    [DataField]
    public EntProtoId SparkEffect = "EffectSparks";

    [ViewVariables]
    public WGRamstickFlavour Flavour;

    [ViewVariables]
    public TimeSpan Until;

    /// <summary>When each stick in the window was eaten.</summary>
    [ViewVariables]
    public List<TimeSpan> Eaten = new();

    [ViewVariables]
    public TimeSpan HiccupsUntil;

    [ViewVariables]
    public TimeSpan NextHiccup;

    [ViewVariables]
    public TimeSpan NextHum;
}
