using Content.Shared.NPC.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// A chop-shop drydock console: it only breaks hulls, pays a share of the ship's value in thalers printed by the console
/// as the tiles come off, and posts a warrant on whoever breaks a ship that is neither theirs nor an outlaw's.
/// </summary>
[RegisterComponent]
public sealed partial class WGDrydockChopShopComponent : Component
{
    /// <summary>Share of the ship's value (its shipyard price, else its appraisal) paid for breaking all of it.</summary>
    [DataField]
    public float ValueShare = 0.8f;

    /// <summary>
    /// Share of what a voucher's materials are worth paid for a ship bought with one. Above 0.5 a loop opens: a sheet of
    /// plastitanium sells for 150 less than PDV Helios charges, and half a sheet, worth 300, stays in the faction's stock.
    /// </summary>
    [DataField]
    public float VoucherShare = 0.4f;

    /// <summary>Reward on the warrant posted on whoever breaks lawful property; 0 posts none.</summary>
    [DataField]
    public int WarrantReward = 15000;

    /// <summary>NPC factions whose encounter ships anyone may break.</summary>
    [DataField]
    public HashSet<ProtoId<NpcFactionPrototype>> OutlawFactions = new();
}
