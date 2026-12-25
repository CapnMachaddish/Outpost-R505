using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceSynth.Software;

/// <summary>A program for the core of a Synth, an IPC or a Protogen. While it runs, the body has its components.</summary>
[Prototype("wgSynthProgram")]
public sealed partial class WGSynthProgramPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>How many blocks of memory it takes.</summary>
    [DataField]
    public int Blocks = 1;

    /// <summary>Whether running it costs charge, or hunger in a body of flesh.</summary>
    [DataField]
    public bool Draws = true;

    /// <summary>Whether it needs a chassis: it works on a power cell or on overclock heat, and flesh has neither.</summary>
    [DataField]
    public bool Chassis;

    /// <summary>Whether a core comes with it (<see cref="WGSynthCoreComponent.HasStarters"/>).</summary>
    [DataField]
    public bool Starter;

    /// <summary>What the body gets while the program runs.</summary>
    [DataField]
    public ComponentRegistry Components = new();
}

/// <summary>The jobs Batch and Two hands work with, by the class name of the do-after event. Anything left out is not one.</summary>
[Prototype("wgSynthJobs")]
public sealed partial class WGSynthJobsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<string> Events = new();
}
