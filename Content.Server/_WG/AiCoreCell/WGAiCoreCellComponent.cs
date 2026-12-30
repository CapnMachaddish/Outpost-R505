using Content.Shared.Access;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AiCoreCell;

/// <summary>An AI core that runs from its grid or from the power cell in it, and that can be unwrenched with a warning while its floor bolts are off.</summary>
[RegisterComponent]
public sealed partial class WGAiCoreCellComponent : Component
{
    /// <summary>The item slot of the cell.</summary>
    public const string Slot = "cell_slot";

    /// <summary>The cell a core comes with.</summary>
    [DataField]
    public EntProtoId StartingCell = "PowerCellHigh";

    /// <summary>Whether the core was given its first cell, so that one that was taken out isn't made anew.</summary>
    [DataField]
    public bool Filled;

    /// <summary>Joules a second the cell gains while the grid runs the core.</summary>
    [DataField]
    public float ChargeRate = 6f;

    /// <summary>
    /// Whether the floor bolts are on. While somebody is the AI of the core, no wrench gets it loose then. A core that comes
    /// loose anyway turns them off, and only its AI turns them on again.
    /// </summary>
    [DataField]
    public bool Bolts = true;

    [DataField]
    public SoundSpecifier BoltsOnSound = new SoundPathSpecifier("/Audio/Machines/boltsdown.ogg");

    [DataField]
    public SoundSpecifier BoltsOffSound = new SoundPathSpecifier("/Audio/Machines/boltsup.ogg");

    /// <summary>Seconds that unwrenching takes on top of what a wrench needs for any machine.</summary>
    [DataField]
    public float ExtraUnwrenchTime = 9f;

    /// <summary>Any of these is needed to unwrench the core. Empty lets anyone.</summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> UnwrenchAccess = new();

    /// <summary>What people nearby hear when somebody starts to unwrench the core.</summary>
    [DataField]
    public SoundSpecifier UnwrenchSound = new SoundPathSpecifier("/Audio/Machines/warning_buzzer.ogg");

    /// <summary>What people nearby hear when the cell runs low.</summary>
    [DataField]
    public SoundSpecifier LowSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    /// <summary>Whether the core was looked at since it was made or loaded.</summary>
    public bool Started;

    /// <summary>How many looks in a row found it on its cell.</summary>
    public int LooksOnCell;

    /// <summary>The lowest level of charge the AI was warned of, in percent.</summary>
    public int Warned = WGAiCoreCellSystem.NotWarned;

    /// <summary>When the next attempt to unwrench the core warns again.</summary>
    public TimeSpan NextWarning;

    /// <summary>Who began to unwrench the core, and with what, so the bolts can stop them.</summary>
    public readonly HashSet<(EntityUid User, EntityUid Tool)> Wrenches = new();
}
