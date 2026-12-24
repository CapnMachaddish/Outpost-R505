using Content.Shared._WG.Augments;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceIpc;

/// <summary>A chassis maker's limb kit: the pair of limbs it dresses, how they look and the one habit they give.</summary>
[Prototype("wgIpcMaker")]
public sealed partial class WGIpcMakerPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>What the habit does and what it costs, in a sentence each.</summary>
    [DataField(required: true)]
    public LocId Description;

    [DataField(required: true)]
    public WGIpcHabit Habit;

    /// <summary>What the limbs look like on a body whose limbs aren't chassis markings, drawn to that body's own shape.</summary>
    [DataField(required: true)]
    public ProtoId<WGAugmentStylePrototype> Style;

    /// <summary>Whether the habit only means something on a chassis, so that the kit refuses a body of flesh.</summary>
    [DataField]
    public bool ChassisOnly;

    /// <summary>The chassis marking for each limb of the pair, hands or feet included. All of them have to be on.</summary>
    [DataField(required: true)]
    public Dictionary<HumanoidVisualLayers, ProtoId<MarkingPrototype>> Limbs = new();
}

/// <summary>What a pair of limbs from one maker does. Each comes with a price, and a chassis has one at a time.</summary>
[Serializable, NetSerializable]
public enum WGIpcHabit : byte
{
    /// <summary>Plain limbs, whatever they look like.</summary>
    None,

    /// <summary>Drags crates and lockers at full speed; slower with hand tools.</summary>
    Haul,

    /// <summary>Holds on to a hull without magboots; slow while it does.</summary>
    Grip,

    /// <summary>Feels a pulse and wounds under clothing; the hands come off more easily.</summary>
    Touch,

    /// <summary>Lights in the wrists; they drain the cell.</summary>
    Lamp,

    /// <summary>With the whole pair, an arm or a hand goes back on firmly; putting them on takes twice as long.</summary>
    Snap,

    /// <summary>The chassis uses less charge; filling the cell in it takes twice as long, whatever fills it.</summary>
    Thrift,

    /// <summary>Rushing air and crashes don't throw it; heavy, loud steps.</summary>
    Brace,
}
