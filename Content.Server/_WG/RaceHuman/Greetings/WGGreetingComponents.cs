using Content.Shared._WG.RaceHuman.Greetings;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceHuman.Greetings;

/// <summary>Knows other peoples' manners: its owner can greet someone the way that person's own race does.</summary>
[RegisterComponent]
public sealed partial class WGMannersComponent : Component;

/// <summary>Whom this person greeted or was greeted by, and how.</summary>
[RegisterComponent, Access(typeof(WGGreetingSystem))]
public sealed partial class WGGreeterComponent : Component
{
    /// <summary>When each person can be greeted again.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Again = new();

    /// <summary>The greeting each person can still return.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, ProtoId<WGGreetingPrototype>> Given = new();
}
