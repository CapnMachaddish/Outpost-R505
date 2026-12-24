using Content.Server._WG.Synthetics;
using Content.Shared.Alert;
using Content.Shared.FixedPoint;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// A body that keeps a list of the repairs to its machine parts, and can carry the tag of whoever gave it a full service.
/// Both last as long as the body does: nothing is saved between rounds.
/// </summary>
[RegisterComponent]
public sealed partial class WGServiceRecordComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGIpcServiceOffer";

    /// <summary>How many repairs the list holds; the oldest goes first.</summary>
    [DataField]
    public int MaxEntries = 10;

    /// <summary>The same work by the same hands within this long is one line on the list.</summary>
    [DataField]
    public TimeSpan MergeWithin = TimeSpan.FromMinutes(2);

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan ServiceTime = TimeSpan.FromSeconds(90);

    [DataField]
    public List<ProtoId<StackPrototype>> Cables = new() { "Cable", "CableMV", "CableHV" };

    [DataField]
    public int CableCost = 5;

    /// <summary>Welding fuel a service burns; a small welder holds 100.</summary>
    [DataField]
    public FixedPoint2 FuelCost = 10;

    /// <summary>How long a tag stays fresh.</summary>
    [DataField]
    public TimeSpan TagTime = TimeSpan.FromMinutes(45);

    /// <summary>What the wait between readings is multiplied by under a fresh tag, for a body with no chassis to cool.</summary>
    [DataField]
    public float TagReadingWait = 0.5f;

    /// <summary>What the heat of overclocking is multiplied by under a fresh tag.</summary>
    [DataField]
    public float TagHeat = 0.75f;

    /// <summary>A hit to the torso of this much damage knocks the tag off.</summary>
    [DataField]
    public FixedPoint2 TagBreaksAt = 15;

    /// <summary>The repairs, oldest first.</summary>
    [ViewVariables]
    public List<WGServiceEntry> Entries = new();

    [ViewVariables]
    public WGServiceTag? Tag;
}

/// <summary>One line on the list: what was done to what, by whom, and how far into the shift.</summary>
public sealed class WGServiceEntry
{
    /// <summary>Null for a full service.</summary>
    public WGChassisRepair? Kind;

    public string Subject = string.Empty;

    /// <summary>The name the mechanic went by then, or null for the chassis itself.</summary>
    public string? By;

    public TimeSpan At;
}

/// <summary>The tag a full service leaves.</summary>
public sealed record WGServiceTag(string By, TimeSpan At, TimeSpan Until);

/// <summary>Someone who has offered a chassis a full service.</summary>
[RegisterComponent]
public sealed partial class WGServiceMechanicComponent : Component
{
    [ViewVariables]
    public EntityUid Chassis;

    /// <summary>The multitool they work with.</summary>
    [ViewVariables]
    public EntityUid Tool;
}

/// <summary>A torso with a service tag on it.</summary>
[RegisterComponent]
public sealed partial class WGServiceTagPartComponent : Component
{
    [ViewVariables]
    public EntityUid Chassis;
}
