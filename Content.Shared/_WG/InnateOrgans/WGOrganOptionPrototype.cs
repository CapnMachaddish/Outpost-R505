using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>An organ a player can pick for a character in the character studio, for points.</summary>
[Prototype("wgOrganOption")]
public sealed partial class WGOrganOptionPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>What holds the organ back, shown under its description.</summary>
    [DataField]
    public LocId? Limit;

    /// <summary>What a medic should know about it, shown under the organ on the health analyzer.</summary>
    [DataField]
    public LocId? Note;

    /// <summary>The organ it puts in the body; left out, the body's own organ in <see cref="Slot"/>.</summary>
    [DataField]
    public EntProtoId? Organ;

    /// <summary>
    /// The organ slot. One of the body's own replaces the organ in it; one that starts with
    /// <see cref="InnateOrganRules.AddedSlotPrefix"/> adds an organ. No slot may contain another's id.
    /// </summary>
    [DataField(required: true)]
    public string Slot = string.Empty;

    /// <summary>Components the organ is given before it goes in.</summary>
    [DataField]
    public ComponentRegistry OrganComponents = new();

    /// <summary>What it gives its body, for one without an organ of its own. Others say so on the organ.</summary>
    [DataField]
    public ComponentRegistry Grants = new();

    /// <summary>The kinds of body part it may go in; empty for any.</summary>
    [DataField]
    public HashSet<BodyPartType> Hosts = new();

    /// <summary>Where it goes unless the player puts it elsewhere.</summary>
    [DataField]
    public WGAugmentSlot Home = WGAugmentSlot.Chest;

    [DataField]
    public WGOrganDelivery Delivery;

    /// <summary>Points it costs; a drawback gives points back.</summary>
    [DataField]
    public int Cost;

    /// <summary>Points it costs on top of <see cref="Cost"/> anywhere but at <see cref="Home"/>.</summary>
    [DataField]
    public int MoveCost;

    /// <summary>Whether it comes with an action, of which a character may only have so many.</summary>
    [DataField]
    public bool Active;

    /// <summary>
    /// Whether it is for private interactions: free, only for adult characters, and counted against a limit of its own.
    /// </summary>
    [DataField]
    public bool Adult;

    /// <summary>Whether losing the part it is in kills.</summary>
    [DataField]
    public bool Vital;

    /// <summary>Whether it does nothing without wings that show.</summary>
    [DataField]
    public bool NeedsWings;

    /// <summary>Whether it does nothing outside a tail, or a torso with a tail that shows.</summary>
    [DataField]
    public bool NeedsTail;

    /// <summary>The gas it breathes, for lungs that breathe another than the species'.</summary>
    [DataField]
    public WGBreath? Breathes;

    /// <summary>Only one organ of a group can be picked.</summary>
    [DataField]
    public string? Exclusive;

    /// <summary>Organs it can't share a body with, whichever of the two says so.</summary>
    [DataField]
    public HashSet<ProtoId<WGOrganOptionPrototype>> Excludes = new();

    /// <summary>The blood chemistry it needs the species to have, which its owner then can't change.</summary>
    [DataField]
    public ProtoId<WGBloodChemistryPrototype>? NativeBlood;

    [DataField]
    public HashSet<WGBiotype> Biotypes = new() { WGBiotype.Organic };

    /// <summary>Species it does nothing for, such as those that have it already.</summary>
    [DataField]
    public HashSet<ProtoId<SpeciesPrototype>> SpeciesBlacklist = new();

    /// <summary>Traits it can't be had with.</summary>
    [DataField]
    public HashSet<ProtoId<TraitPrototype>> TraitBlacklist = new();

    /// <summary>What the player chooses about it. The first option of each is the default.</summary>
    [DataField]
    public List<WGOrganSetting> Settings = new();

    [DataField]
    public WGOrganGroup Group;

    [DataField]
    public int Order;

    /// <summary>A Font Awesome icon name.</summary>
    [DataField]
    public string Icon = "gear";
}

/// <summary>One thing a player chooses about an organ, such as its venom. Named by <c>wg-organ-setting-(id)</c>.</summary>
[DataDefinition]
public sealed partial class WGOrganSetting
{
    [DataField(required: true)]
    public string Id = string.Empty;

    /// <summary>What it can be, each named by <c>wg-organ-setting-(id)-(option)</c>.</summary>
    [DataField(required: true)]
    public List<string> Options = new();
}

/// <summary>The markings that show wings, as they are spread over several marking categories.</summary>
[Prototype("wgWingMarkings")]
public sealed partial class WGWingMarkingsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public HashSet<ProtoId<MarkingPrototype>> Markings = new();

    /// <summary>Markings named like wings that nobody flies with.</summary>
    [DataField]
    public HashSet<ProtoId<MarkingPrototype>> NotWings = new();
}

/// <summary>How the studio groups the organs.</summary>
public enum WGOrganGroup : byte
{
    Breathing,
    Digestion,
    Blood,
    Senses,
    Glands,
    Skin,
    Weapons,
    Movement,
    Drawbacks,
    Placement,
    Adult,
}

/// <summary>The gases a body's survival gear comes with.</summary>
public enum WGBreath : byte
{
    Oxygen,
    Nitrogen,
    Water,
    Plasma,
}

/// <summary>Whether an organ is used through the part it is in.</summary>
public enum WGOrganDelivery : byte
{
    None,

    /// <summary>It strikes with that part, see <see cref="InnateOrganRules.StrikeOf"/>.</summary>
    Strike,

    /// <summary>It doses a partner with that part during private interactions, reached as a strike would.</summary>
    Dose,
}

/// <summary>How a gland in a part strikes.</summary>
public enum WGStrike : byte
{
    Bite,
    Claw,
    Kick,
    Sting,

    /// <summary>Whoever hits the body unarmed is struck.</summary>
    Skin,
}
