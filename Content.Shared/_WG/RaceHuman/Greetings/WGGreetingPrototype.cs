using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceHuman.Greetings;

/// <summary>
/// How a race greets someone. Anyone may be the one doing it, so the text can't count on a tail, wings or a screen.
/// </summary>
[Prototype("wgGreeting")]
public sealed partial class WGGreetingPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Whose custom it is; the fallback has none.</summary>
    [DataField]
    public ProtoId<SpeciesPrototype>? Species;

    /// <summary>
    /// What it is called, such as "shake hands". The lines for the greeter, the one greeted and everyone else are under
    /// the same key with -self, -target and -others.
    /// </summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>Whether it touches the other person. With someone who is averse to touch it becomes a wave.</summary>
    [DataField]
    public bool Touch;
}
