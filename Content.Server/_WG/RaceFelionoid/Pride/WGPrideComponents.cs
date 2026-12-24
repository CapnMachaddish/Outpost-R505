using Content.Shared._Onyx.Wounds;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceFelionoid.Pride;

/// <summary>Claws that open a fresh kill without a knife, and a habit of sharing it.</summary>
[RegisterComponent]
public sealed partial class WGPrideHostComponent : Component
{
    /// <summary>How long after a death a body is still a fresh kill.</summary>
    [DataField]
    public TimeSpan FreshFor = TimeSpan.FromMinutes(5);

    /// <summary>How many times as long as a knife the claws take on an animal.</summary>
    [DataField]
    public float ClawDelayFactor = 2f;

    /// <summary>How long the claws take on a person.</summary>
    [DataField]
    public TimeSpan PersonDelay = TimeSpan.FromSeconds(16);

    /// <summary>What a person's body gives, once.</summary>
    [DataField]
    public EntProtoId PersonCut = "WGMeatPerson";

    [DataField]
    public int PersonCuts = 2;

    /// <summary>The wounds that clawing leaves on a person, on the torso and on one arm.</summary>
    [DataField]
    public ProtoId<WoundPrototype> Wound = "WGWolfmedClawLacerationWound";

    [DataField]
    public float TorsoSeverity = 14f;

    [DataField]
    public float ArmSeverity = 8f;

    /// <summary>How long the cuts of a kill make a shared meal.</summary>
    [DataField]
    public TimeSpan FeastTime = TimeSpan.FromMinutes(10);

    /// <summary>How near the host has to be for a meal to count, in tiles.</summary>
    [DataField]
    public float FeastRange = 5f;

    [DataField]
    public SoundSpecifier? ClawSound;
}

/// <summary>When this body died. Gone again if it comes back to life.</summary>
[RegisterComponent]
public sealed partial class WGDiedAtComponent : Component
{
    [ViewVariables]
    public TimeSpan At;
}

/// <summary>A person's body that was clawed open. It gives nothing a second time, not even after it was revived.</summary>
[RegisterComponent]
public sealed partial class WGClawedOpenComponent : Component;

/// <summary>Food cut from a kill that a Felionoid clawed open, or made from such a cut.</summary>
[RegisterComponent, Access(typeof(WGPrideMealSystem))]
public sealed partial class WGPrideCutComponent : Component
{
    /// <summary>It is the flesh of a person, which it says for as long as it exists.</summary>
    [DataField]
    public bool Person;

    /// <summary>The meal it belongs to. Not saved: a meal is long over by then.</summary>
    [ViewVariables]
    public WGFeast? Feast;

    /// <summary>Who is eating it. The food's own events name whoever holds the spoon.</summary>
    [ViewVariables]
    public EntityUid? Eater;
}

/// <summary>One kill and everyone who eats from it.</summary>
public sealed class WGFeast
{
    /// <summary>The Felionoid who opened the kill.</summary>
    public EntityUid Host;

    /// <summary>The host's name as everyone saw it then.</summary>
    public string HostName = string.Empty;

    /// <summary>The first person the host handed a cut to.</summary>
    public EntityUid? Guest;

    public string GuestName = string.Empty;

    public float Range;

    public TimeSpan Until;

    /// <summary>Everyone who finished a piece of it near the host.</summary>
    public readonly HashSet<EntityUid> Ate = new();

    /// <summary>Everyone who had their comfort from it. Nobody gets it twice.</summary>
    public readonly HashSet<EntityUid> Comforted = new();
}
