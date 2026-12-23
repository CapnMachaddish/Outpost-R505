using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceHuman.Jobs;

/// <summary>A kind of timed job, such as building or welding, as the do-after events that belong to it.</summary>
[Prototype("wgJobKind")]
public sealed partial class WGJobKindPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Class names of the do-after events that are this kind of job.</summary>
    [DataField(required: true)]
    public List<string> Events = new();

    /// <summary>Whether doing it again and again builds up a Human's rhythm.</summary>
    [DataField]
    public bool Rhythm = true;

    /// <summary>Whether someone can lend a hand with it.</summary>
    [DataField]
    public bool Help = true;
}
