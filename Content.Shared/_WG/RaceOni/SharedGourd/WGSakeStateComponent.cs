using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceOni.SharedGourd;

/// <summary>What sake from a gourd is doing to an Oni: really drunk on it, or paying for it afterwards.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGSakeStateComponent : Component
{
    /// <summary>Really drunk on it now, not just tipsy.</summary>
    [DataField, AutoNetworkedField]
    public bool Drunk;

    /// <summary>It wore off a short while ago, and they catch no breath in a fight.</summary>
    [DataField, AutoNetworkedField]
    public bool Hungover;

    /// <summary>What being drunk multiplies their gun spread by.</summary>
    [DataField, AutoNetworkedField]
    public float Spread = 2f;

    /// <summary>What being drunk multiplies the stamina a swing costs by.</summary>
    [DataField, AutoNetworkedField]
    public float SwingCost = 1.25f;

    /// <summary>When they last had sake from a gourd in their blood; null once they have sobered up.</summary>
    [ViewVariables]
    public TimeSpan? LastSake;

    [ViewVariables]
    public TimeSpan HangoverEnds;
}

/// <summary>An Oni, whom sake from a gourd makes feel less pain. It does nothing of the kind for anyone else.</summary>
[RegisterComponent]
public sealed partial class WGSakeDrinkerComponent : Component
{
    /// <summary>Pain units the drunkenness dulls, the same as an analgesic pill.</summary>
    [DataField]
    public float Relief = 20f;

    /// <summary>
    /// The painkiller dose it counts as. It is the pill's own, so a pill on top is the same dose again and the two never
    /// add up.
    /// </summary>
    [DataField]
    public string Dose = "WGWolfmedAnalgesic";

    [DataField]
    public float Spread = 2f;

    [DataField]
    public float SwingCost = 1.25f;

    /// <summary>How long they catch no breath in a fight once it wears off.</summary>
    [DataField]
    public TimeSpan Hangover = TimeSpan.FromMinutes(3);
}

/// <summary>Raised on a body each time it metabolises sake that came out of a gourd.</summary>
[ByRefEvent]
public readonly record struct WGGourdSakeEvent;
