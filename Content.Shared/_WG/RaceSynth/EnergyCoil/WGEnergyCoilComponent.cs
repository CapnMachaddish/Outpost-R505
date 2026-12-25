using Content.Shared.DoAfter;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth.EnergyCoil;

/// <summary>
/// A Synth's energy coil: a second tank, filled at an APC and spent by hand. It is no battery, so nothing that looks for
/// one drains it, sells it or charges it.
/// </summary>
[RegisterComponent]
public sealed partial class WGEnergyCoilComponent : Component
{
    /// <summary>Charge held. A coil out of its body holds none.</summary>
    [ViewVariables]
    public float Charge;

    [DataField]
    public float MaxCharge = 20000f;

    /// <summary>The most one pull takes from an APC, and the most one touch gives a battery.</summary>
    [DataField]
    public float Pull = 5000f;

    /// <summary>How long one pull or one touch takes.</summary>
    [DataField]
    public TimeSpan PullTime = TimeSpan.FromSeconds(4);

    /// <summary>A machine that draws more than this a second is too big to run by hand.</summary>
    [DataField]
    public float MaxLoad = 1000f;

    /// <summary>The least any machine is billed a second.</summary>
    [DataField]
    public float MinLoad = 1f;

    /// <summary>Share of the charge spent on a weapon that reaches it.</summary>
    [DataField]
    public float WeaponShare = 0.5f;

    /// <summary>
    /// Tags of the power cells made for anything. Any other battery that can feed a gun counts as a weapon.
    /// </summary>
    [DataField]
    public List<ProtoId<TagPrototype>> OrdinaryCells = new() { "PowerCell", "PowerCellSmall", "PotatoBattery", "PowerCage" };

    /// <summary>How long after one weapon the next can be filled.</summary>
    [DataField]
    public TimeSpan WeaponWait = TimeSpan.FromMinutes(1);

    /// <summary>Above this share of full the coil is hot: it hums, it glows and it is dangerous.</summary>
    [DataField]
    public float HotShare = 0.5f;

    /// <summary>What shock does to a Synth with a hot coil, as a multiple.</summary>
    [DataField]
    public float ShockMultiplier = 2f;

    /// <summary>How long a hot coil that dumps its charge stuns.</summary>
    [DataField]
    public TimeSpan DumpStun = TimeSpan.FromSeconds(4);

    /// <summary>How many limbs a dump shorts out.</summary>
    [DataField]
    public int DumpShorts = 2;

    /// <summary>Severity of each short; an overheated overclock puts the same on a limb.</summary>
    [DataField]
    public float DumpShortSeverity = 8f;

    /// <summary>The light and hum a hot coil gives the body.</summary>
    [DataField]
    public EntProtoId Glow = "WGSynthCoilGlow";

    [DataField]
    public SoundSpecifier FillSound = new SoundCollectionSpecifier("sparks");
}

/// <summary>On a Synth's body while its frame holds an energy coil.</summary>
[RegisterComponent]
public sealed partial class WGCoilBodyComponent : Component
{
    [ViewVariables]
    public EntityUid Coil;

    /// <summary>When the coil can fill the next weapon.</summary>
    [ViewVariables]
    public TimeSpan NextWeapon;
}

/// <summary>On a Synth's body while its coil is hot.</summary>
[RegisterComponent]
public sealed partial class WGCoilHotComponent : Component
{
    [ViewVariables]
    public float ShockMultiplier = 2f;

    /// <summary>The light and hum, attached to the body.</summary>
    [ViewVariables]
    public EntityUid? Glow;
}

/// <summary>On a Synth's body while it runs a machine on its coil.</summary>
[RegisterComponent]
public sealed partial class WGCoilFeedingComponent : Component
{
    [ViewVariables]
    public EntityUid Machine;

    /// <summary>The hand on the machine. It has to stay empty.</summary>
    [ViewVariables]
    public string Hand = string.Empty;

    [ViewVariables]
    public DoAfterId? Job;

    [ViewVariables]
    public TimeSpan NextBill;
}

/// <summary>A battery that was filled from a coil. That charge adds nothing to what it sells for.</summary>
[RegisterComponent]
public sealed partial class WGCoilChargedComponent : Component
{
    [DataField]
    public float Charge;
}

/// <summary>Filling the coil at an APC.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCoilFillDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Giving a battery charge from the coil.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCoilGiveDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A hand on a machine that runs on the coil. Its bar shows how long the coil will last.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCoilFeedDoAfterEvent : SimpleDoAfterEvent;