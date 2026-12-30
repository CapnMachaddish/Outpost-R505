using Content.Shared._Onyx.Wounds;
using Content.Shared.DoAfter;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSkrell.Study;

/// <summary>What a Skrell spent a century on.</summary>
[Serializable, NetSerializable]
public enum WGStudyField : byte
{
    Medicine,
    Stars,
    Life,
    Machines,
    History,
}

/// <summary>Someone who studied one field for a century and can look closely at things in it. A trait adds this.</summary>
[RegisterComponent]
public sealed partial class WGStudiedComponent : Component
{
    [DataField(required: true)]
    public WGStudyField Field;

    /// <summary>How long a close look takes.</summary>
    [DataField]
    public TimeSpan LookTime = TimeSpan.FromSeconds(3);

    /// <summary>How near the thing has to be, in tiles.</summary>
    [DataField]
    public float Range = 2f;
}

/// <summary>
/// What someone who studied <see cref="Field"/> can tell about a kind of thing. A note gives names and history: never
/// numbers, who someone is, what something holds or what a faction hides.
/// </summary>
[Prototype("wgStudyNote")]
public sealed partial class WGStudyNotePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public WGStudyField Field;

    [DataField(required: true)]
    public LocId Text;

    /// <summary>The things it is about, with everything that inherits from them. A closer note wins.</summary>
    [DataField]
    public List<EntProtoId> Entities = new();

    /// <summary>The wounds it is about, for <see cref="WGStudyField.Medicine"/>.</summary>
    [DataField]
    public List<ProtoId<WoundPrototype>> Wounds = new();

    /// <summary>The lore book page to open with it.</summary>
    [DataField]
    public ProtoId<GuideEntryPrototype>? Lore;
}

/// <summary>A close look at something, run on the one who looks.</summary>
[Serializable, NetSerializable]
public sealed partial class WGStudyDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Has a client open a page of its lore book.</summary>
[Serializable, NetSerializable]
public sealed class WGOpenLoreEvent(string entry) : EntityEventArgs
{
    public readonly string Entry = entry;
}
