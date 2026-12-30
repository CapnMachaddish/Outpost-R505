using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth.Software;

/// <summary>
/// What runs programs in a head: a Synth's CCU, an IPC's positronic brain or a Protogen's brain. Holds the ones it knows and
/// the ones it runs. It only works in a body with <see cref="WGProgramHostComponent"/>.
/// </summary>
[RegisterComponent]
public sealed partial class WGSynthCoreComponent : Component
{
    /// <summary>Blocks of memory for running programs.</summary>
    [DataField]
    public int Blocks = 4;

    [DataField]
    public TimeSpan LoadTime = TimeSpan.FromSeconds(5);

    /// <summary>What each running program adds to the draw, as a share of it.</summary>
    [DataField]
    public float ProgramDraw = 0.25f;

    /// <summary>What each running program adds to the hunger of a body of flesh, as a share of it.</summary>
    [DataField]
    public float ProgramAppetite = 1f;

    /// <summary>Whether it comes with the starter programs. A brain of flesh doesn't: those need a chassis.</summary>
    [DataField]
    public bool HasStarters = true;

    /// <summary>How long a copy takes over Trinary.</summary>
    [DataField]
    public TimeSpan CopyTime = TimeSpan.FromMinutes(1);

    /// <summary>How long the other one has to answer.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(30);

    /// <summary>How long between two offers read out on Trinary.</summary>
    [DataField]
    public TimeSpan OfferWait = TimeSpan.FromSeconds(30);

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGProgramAsk";

    [DataField]
    public List<ProtoId<WGSynthProgramPrototype>> Library = new();

    [ViewVariables]
    public List<ProtoId<WGSynthProgramPrototype>> Active = new();

    /// <summary>The limb that heat routing last sent heat into, and when. Kept here so that loading the program again forgets nothing.</summary>
    [ViewVariables]
    public EntityUid HeatedLimb;

    [ViewVariables]
    public TimeSpan? HeatedAt;

    /// <summary>The player whose saved character this core is, with the slot and name it is saved under. Null for one that isn't saved.</summary>
    [ViewVariables]
    public NetUserId? Player;

    [ViewVariables]
    public int Slot;

    [ViewVariables]
    public string Character = string.Empty;
}

/// <summary>A species whose core can run programs: on the mobs of Synths, IPCs and Protogens, whatever their biotype.</summary>
[RegisterComponent]
public sealed partial class WGProgramHostComponent : Component;

/// <summary>A body with a working core in it.</summary>
[RegisterComponent]
public sealed partial class WGSynthMemoryComponent : Component
{
    [ViewVariables]
    public EntityUid Core;

    /// <summary>The program being loaded, and when it is in.</summary>
    [ViewVariables]
    public ProtoId<WGSynthProgramPrototype>? Loading;

    [ViewVariables]
    public TimeSpan LoadEnd;

    /// <summary>The program others can ask for over Trinary.</summary>
    [ViewVariables]
    public ProtoId<WGSynthProgramPrototype>? Offer;

    [ViewVariables]
    public TimeSpan NextOffer;

    /// <summary>What this body has asked another for.</summary>
    [ViewVariables]
    public ProtoId<WGSynthProgramPrototype>? Wanted;
}

/// <summary>The action that opens the program window, on a body with a core and no chassis panel to show it.</summary>
[RegisterComponent]
public sealed partial class WGProgramActionComponent : Component
{
    [DataField]
    public EntityUid? Action;
}

/// <summary>A body that has its program window open now.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGProgramWindowComponent : Component;

/// <summary>A body of flesh that runs programs now, and pays for them in hunger.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGProgramAppetiteComponent : Component
{
    /// <summary>What is added to its hunger, as a share of it.</summary>
    [ViewVariables]
    public float Share;

    [ViewVariables]
    public TimeSpan NextMeal;
}

/// <summary>A copy of a program on its way to this body over Trinary.</summary>
[RegisterComponent]
public sealed partial class WGProgramCopyComponent : Component
{
    [ViewVariables]
    public EntityUid From;

    [ViewVariables]
    public ProtoId<WGSynthProgramPrototype> Program;

    [ViewVariables]
    public TimeSpan End;

    /// <summary>The two players who agreed to it.</summary>
    [ViewVariables]
    public NetUserId Sender;

    [ViewVariables]
    public NetUserId Taker;
}

/// <summary>A data stick with a program on it. Reading it in uses it up and leaves a blank.</summary>
[RegisterComponent]
public sealed partial class WGProgramStickComponent : Component
{
    [DataField(required: true)]
    public ProtoId<WGSynthProgramPrototype> Program;

    [DataField]
    public TimeSpan ReadTime = TimeSpan.FromSeconds(5);

    [DataField]
    public EntProtoId Blank = "WGNeurowareStick";
}

[Serializable, NetSerializable]
public sealed partial class WGProgramLoadDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public string Program = string.Empty;

    private WGProgramLoadDoAfterEvent()
    {
    }

    public WGProgramLoadDoAfterEvent(string program)
    {
        Program = program;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public sealed partial class WGProgramReadDoAfterEvent : SimpleDoAfterEvent;
