using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.TrenchWar;

/// <summary>
/// An army's brassard: its wearer is one of that army to its soldiers and an enemy to the other's, until it comes off.
/// </summary>
[RegisterComponent]
public sealed partial class WGTrenchBrassardComponent : Component
{
    /// <summary>The army's faction.</summary>
    [DataField(required: true)]
    public ProtoId<NpcFactionPrototype> Faction;

    /// <summary>What the wearer is told as it goes on.</summary>
    [DataField]
    public LocId Worn = "wg-trench-brassard-worn";

}

/// <summary>On whoever wears a brassard: the factions they had before it went on, to give back.</summary>
[RegisterComponent]
public sealed partial class WGTrenchBrassardWearerComponent : Component
{
    public List<ProtoId<NpcFactionPrototype>> Before = new();
}

/// <summary>Puts a brassard's wearer on its army's side, and takes them off it again.</summary>
public sealed partial class WGTrenchBrassardSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTrenchBrassardComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WGTrenchBrassardComponent, GotUnequippedEvent>(OnUnequipped);
    }

    private void OnEquipped(Entity<WGTrenchBrassardComponent> ent, ref GotEquippedEvent args)
    {
        // Worn, not pocketed; and a soldier issued one is already his army's.
        var wearer = args.Equipee;
        if ((args.SlotFlags & SlotFlags.NECK) == 0 || HasComp<WGTrenchBrassardWearerComponent>(wearer))
            return;

        var member = EnsureComp<NpcFactionMemberComponent>(wearer);
        if (_factions.IsMember((wearer, member), ent.Comp.Faction))
            return;

        // Every other allegiance comes off with it: either army shoots whoever is in a faction it is at war with.
        AddComp<WGTrenchBrassardWearerComponent>(wearer).Before.AddRange(member.Factions);
        _factions.ClearFactions((wearer, member), false);
        _factions.AddFaction((wearer, member), ent.Comp.Faction);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Worn), wearer, wearer, PopupType.Medium);
    }

    private void OnUnequipped(Entity<WGTrenchBrassardComponent> ent, ref GotUnequippedEvent args)
    {
        var wearer = args.Equipee;
        if ((args.SlotFlags & SlotFlags.NECK) == 0 || TerminatingOrDeleted(wearer)
            || !TryComp<WGTrenchBrassardWearerComponent>(wearer, out var worn))
            return;

        var member = EnsureComp<NpcFactionMemberComponent>(wearer);
        _factions.ClearFactions((wearer, member), false);
        foreach (var faction in worn.Before)
        {
            _factions.AddFaction((wearer, member), faction);
        }

        RemComp<WGTrenchBrassardWearerComponent>(wearer);
    }
}
