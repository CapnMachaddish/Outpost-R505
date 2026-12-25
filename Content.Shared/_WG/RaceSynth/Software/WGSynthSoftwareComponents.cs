using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth.Software;

/// <summary>A Synth's CCU: the programs it knows and the ones it runs.</summary>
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

    /// <summary>How long a copy takes over Trinary.</summary>
    [DataField]
    public TimeSpan CopyTime = TimeSpan.FromMinutes(1);

    /// <summary>How long the other Synth has to answer.</summary>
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

/// <summary>A body with a Synth's core in it.</summary>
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

    /// <summary>What this Synth has asked another for.</summary>
    [ViewVariables]
    public ProtoId<WGSynthProgramPrototype>? Wanted;

}

/// <summary>A copy of a program on its way to this Synth over Trinary.</summary>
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

/// <summary>A data stick with a program for a Synth's core. Reading it in uses it up and leaves a blank.</summary>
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
