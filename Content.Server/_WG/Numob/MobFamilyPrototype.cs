using Content.Server.NPC.HTN;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>A group of mobs, matched by faction, parent prototype or whitelist, that shares a set of traits.</summary>
[Prototype]
public sealed partial class MobFamilyPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What the family covers, for people reading the prototypes. No code reads it.</summary>
    [DataField(required: true)]
    public string Desc = string.Empty;

    /// <summary>When several families match a mob, the highest priority wins.</summary>
    [DataField]
    public int Priority;

    /// <summary>Matches mobs in any of these factions.</summary>
    [DataField]
    public List<ProtoId<NpcFactionPrototype>> Factions = new();

    /// <summary>Matches mobs whose prototype is or inherits one of these.</summary>
    [DataField]
    public List<string> Parents = new();

    /// <summary>Matches mobs that pass this whitelist.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Gives the mob AI to members that run a convert root task, as they spawn.</summary>
    [DataField]
    public bool Convert;

    /// <summary>Members whose prototype is or inherits one of these keep their stock AI.</summary>
    [DataField]
    public List<string> Exclude = new();

    /// <summary>Root tasks this family may replace on top of the mobConvertRoots lists.</summary>
    [DataField]
    public List<ProtoId<HTNCompoundPrototype>> Roots = new();

    /// <summary>
    /// Members keep their own root task, whatever it is, and get the family's traits on top of it. For mobs whose
    /// own behaviour numob has no match for.
    /// </summary>
    [DataField]
    public bool KeepRoot;

    /// <summary>Traits every member gets.</summary>
    [DataField]
    public List<ProtoId<MobTraitPrototype>> Traits = new();

    /// <summary>Traits that members do not get from another trait's includes.</summary>
    [DataField]
    public List<ProtoId<MobTraitPrototype>> Without = new();

    /// <summary>
    /// The HTN root task members run, listing the subtrees the family uses in priority order. Null runs
    /// <c>WGNumobCompound</c>. Every branch of it must be one the family's traits can run.
    /// </summary>
    [DataField]
    public ProtoId<HTNCompoundPrototype>? Root;

    /// <summary>
    /// Members run numob, and convert if <see cref="Convert"/> is set, whatever <c>wg.npc.numob</c> and
    /// <c>wg.npc.numob_convert</c> say, as numob is their only brain.
    /// </summary>
    [DataField]
    public bool Always;

    /// <summary>Jobs the family's tree must be able to run, including every active stage.</summary>
    [DataField]
    public List<string> ExpectedJobs = new();

    /// <summary>The numob demo's mob swap leaves members in place, as another module spawns and owns them.</summary>
    [DataField]
    public bool DemoKeep;

    /// <summary>
    /// Families whose members these mobs fight on sight, whatever their factions say, and never count as allies. One-way:
    /// list both sides for a feud.
    /// </summary>
    [DataField]
    public List<ProtoId<MobFamilyPrototype>> HostileTo = new();

    /// <summary>Families whose members these mobs count as allies and never fight, whatever their factions say.</summary>
    [DataField]
    public List<ProtoId<MobFamilyPrototype>> AlliedWith = new();

    /// <summary>
    /// Families whose members these mobs leave be until one hurts them. Unlike <see cref="AlliedWith"/> they are not
    /// allies: no alerts, no holding fire for them.
    /// </summary>
    [DataField]
    public List<ProtoId<MobFamilyPrototype>> Spares = new();
}

/// <summary>How a mob's family stands toward another mob's, from <see cref="MobFamilyPrototype"/>'s relation lists.</summary>
public enum MobFamilyRelation : byte
{
    /// <summary>No relation listed: factions decide.</summary>
    None,

    /// <summary>Fought on sight (<see cref="MobFamilyPrototype.HostileTo"/>).</summary>
    Hostile,

    /// <summary>An ally, never fought (<see cref="MobFamilyPrototype.AlliedWith"/>).</summary>
    Allied,

    /// <summary>Left be until it hurts the mob (<see cref="MobFamilyPrototype.Spares"/>).</summary>
    Spared,
}

/// <summary>A list of root tasks that any converting family may replace, and of mobs no family converts.</summary>
[Prototype]
public sealed partial class MobConvertRootsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The HTN root tasks a converting family may replace.</summary>
    [DataField]
    public List<ProtoId<HTNCompoundPrototype>> Roots = new();

    /// <summary>Root tasks no family converts, such as a turret's or a trader's.</summary>
    [DataField]
    public List<ProtoId<HTNCompoundPrototype>> KeepRoots = new();

    /// <summary>Mobs whose prototype is or inherits one of these are never converted.</summary>
    [DataField]
    public List<string> KeepParents = new();

    /// <summary>Mobs that pass this whitelist are never converted, such as one with a dialogue menu.</summary>
    [DataField]
    public EntityWhitelist? KeepWhitelist;
}
