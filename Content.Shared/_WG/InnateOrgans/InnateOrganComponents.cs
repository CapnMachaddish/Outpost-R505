using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>
/// An organ that gives the body it works in components, and takes back only those nothing else gave. Unlike an organ's
/// OnAdd, that holds for one lost with its limb too.
/// </summary>
[RegisterComponent]
public sealed partial class WGInnateOrganComponent : Component
{
    /// <summary>What it gives, in order; taken back from the last to the first.</summary>
    [DataField]
    public ComponentRegistry Grants = new();

    /// <summary>The option it was picked as, if it was.</summary>
    [DataField]
    public ProtoId<WGOrganOptionPrototype>? Option;

    /// <summary>The body it works in now.</summary>
    [ViewVariables]
    public EntityUid? WorksIn;
}

/// <summary>
/// A gland whose action readies a strike with the part it is in: the next unarmed hit injects what it holds. What it
/// injects, how much and through what armour is its MeleeChemicalInjector's.
/// </summary>
[RegisterComponent]
public sealed partial class WGStrikeGlandComponent : Component
{
    /// <summary>The solution on the gland that it strikes with.</summary>
    [DataField]
    public string Solution = "venom";

    /// <summary>The reagent it makes.</summary>
    [DataField]
    public string Reagent = string.Empty;

    /// <summary>How long a readied strike waits for a hit.</summary>
    [DataField]
    public TimeSpan ReadyTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan RefillInterval = TimeSpan.FromSeconds(20);

    /// <summary>Units made at each interval.</summary>
    [DataField]
    public float RefillAmount = 1f;

    /// <summary>Hunger spent on each interval that makes some.</summary>
    [DataField]
    public float RefillHunger = 1f;

    /// <summary>Charge a synthetic spends on it instead.</summary>
    [DataField]
    public float RefillCharge = 10f;

    [DataField]
    public EntProtoId Action = "WGActionReadyStrike";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public SoundSpecifier? ReadySound;

    [DataField]
    public SoundSpecifier? StrikeSound;

    /// <summary>When the readied strike lapses; null while none is.</summary>
    [ViewVariables]
    public TimeSpan? ReadyUntil;

    [ViewVariables]
    public TimeSpan NextRefill;
}

/// <summary>Marrow that mends the body. Only marks the organ, for surgery.</summary>
[RegisterComponent]
public sealed partial class WGMarrowComponent : Component;

/// <summary>A spleen that keeps radiation off the body. Only marks the organ, for surgery.</summary>
[RegisterComponent]
public sealed partial class WGSpleenComponent : Component;

/// <summary>A synthetic that spins thread with the power of its cell, as others do with what they ate.</summary>
[RegisterComponent]
public sealed partial class WGPoweredSpinnerComponent : Component
{
    /// <summary>Charge each length of thread takes.</summary>
    [DataField]
    public float Charge = 20f;
}

/// <summary>Plating that keeps part of the radiation from a synthetic's collector and core.</summary>
[RegisterComponent]
public sealed partial class WGRadShieldingComponent : Component
{
    /// <summary>The share that gets through.</summary>
    [DataField]
    public float Share = 0.5f;
}

/// <summary>Muscles that fly the body. Only marks the organ, for surgery.</summary>
[RegisterComponent]
public sealed partial class WGFlightMusclesComponent : Component;

/// <summary>A stomach that holds a share of what it would.</summary>
[RegisterComponent]
public sealed partial class WGStomachShareComponent : Component
{
    [DataField]
    public float Share = 1f;
}

/// <summary>A mob that flies on wings, which a hardsuit holds down.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGWingedFlyerComponent : Component
{
    /// <summary>Whether it only flies while it has wings that show. A species that flies by nature has them.</summary>
    [DataField]
    public bool NeedsWings;

    /// <summary>Whether its custom body has no wing left. Without a custom body its markings tell.</summary>
    [DataField, AutoNetworkedField]
    public bool Wingless;
}
