using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.Feast;

/// <summary>Someone who can call a feast at a table.</summary>
[RegisterComponent]
public sealed partial class WGFeastHostComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionFeast";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How near the table has to be, in tiles.</summary>
    [DataField]
    public float TableRange = 1.5f;

    /// <summary>How long the feast goes on.</summary>
    [DataField]
    public TimeSpan Time = TimeSpan.FromMinutes(3);

    /// <summary>The wait from calling one feast to the next.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(30);

    /// <summary>How far from the table someone is still at it, in tiles.</summary>
    [DataField]
    public float Range = 4f;

    [DataField]
    public int MaxGuests = 6;

    /// <summary>How many dishes the host has to finish before any of it counts.</summary>
    [DataField]
    public int Dishes = 2;

    /// <summary>What a dish's effect lasts, next to its usual time.</summary>
    [DataField]
    public float Lasting = 1.5f;

    /// <summary>How long the host is stuffed afterwards, and how fast they still walk.</summary>
    [DataField]
    public TimeSpan StuffedTime = TimeSpan.FromMinutes(5);

    [DataField]
    public float StuffedSpeed = 0.9f;

    /// <summary>When this body can call the next one.</summary>
    [ViewVariables]
    public TimeSpan Ready;
}

/// <summary>Someone who ate for two. They walk slower for a while.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGStuffedComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Speed = 0.9f;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Call a feast at the table here.</summary>
public sealed partial class WGFeastActionEvent : InstantActionEvent;
