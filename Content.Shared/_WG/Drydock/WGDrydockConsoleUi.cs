using System.Numerics;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Drydock;

/// <summary>
/// UI key for the drydock console.
/// </summary>
[Serializable, NetSerializable]
public enum WGDrydockConsoleUiKey : byte
{
    Key
}

/// <summary>
/// State of the drydock window: the caller's berthed ship, damage, repair price, job progress, refits and booking.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockConsoleState : BoundUserInterfaceState
{
    /// <summary>Name of the berthed ship, or null when none is docked.</summary>
    public string? ShipName;

    /// <summary>Hull tiles missing from the repair snapshot.</summary>
    public int MissingTiles;

    /// <summary>Parts missing from the repair snapshot.</summary>
    public int MissingParts;

    /// <summary>Anchored structures that need healing.</summary>
    public int DamagedParts;

    /// <summary>Total price of the next repair job, including the base fee.</summary>
    public int RepairPrice;

    /// <summary>Whether a job is running.</summary>
    public bool Working;

    /// <summary>Lowest power ratio among the berth's cranes, 0 to 1.</summary>
    public float PowerRatio = 1f;

    /// <summary>Cranes linked to this console on its grid.</summary>
    public int CraneCount;

    /// <summary>Linked cranes whose arm lane is blocked, so they do no work.</summary>
    public int BlockedCranes;

    /// <summary>Whether the cranes are still moving into place over the ship.</summary>
    public bool Deploying;

    /// <summary>Job progress from 0 to 1.</summary>
    public float Progress;

    /// <summary>Seconds until the running job is estimated to finish, 0 when idle.</summary>
    public float RemainingSeconds;

    /// <summary>Refit lines offered by the console.</summary>
    public List<WGDrydockUpgradeEntry> Upgrades = new();

    /// <summary>Whether the console fits ship modules.</summary>
    public bool ShipModules;

    /// <summary>The module prototype in each of the ship's slots, null where a slot is empty.</summary>
    public List<string?> FittedModules = new();

    /// <summary>Modules the console fits, in display order.</summary>
    public List<WGDrydockModuleEntry> Modules = new();

    /// <summary>Whether this console books work for a berth instead of starting it.</summary>
    public bool Booking;

    /// <summary>Berth booked for this ship, or null if none.</summary>
    public string? BookedBerth;

    /// <summary>Seconds left on the booking.</summary>
    public float BookingSeconds;

    /// <summary>Localized line explaining why nothing can be booked, or null.</summary>
    public string? Notice;

    /// <summary>Whether this console charges materials instead of credits.</summary>
    public bool PaysWithMaterials;

    /// <summary>What Anvilhold would charge in credits for the next repair, for a console that charges materials (#1291).</summary>
    public int AnvilholdQuote;

    /// <summary>Bill of the next repair when paying with materials.</summary>
    public Dictionary<string, int> RepairMaterials = new();

    /// <summary>Parts the next repair takes from the parts silos in place of materials, by prototype.</summary>
    public Dictionary<string, int> RepairParts = new();

    /// <summary>Materials the working cranes and their silos hold.</summary>
    public Dictionary<string, int> StoredMaterials = new();

    /// <summary>Everything the working cranes' parts silos hold.</summary>
    public List<WGDrydockStoredPart> StoredParts = new();

    /// <summary>Reagents the working cranes' chemical silos hold, by prototype.</summary>
    public Dictionary<string, FixedPoint2> StoredChemicals = new();

    /// <summary>What cleaning the Drift soaked into the berthed hull costs, or 0 if there is none to clean.</summary>
    public int CleanDriftPrice;

    /// <summary>Whether the console can record the berthed ship's current fit as what repairs rebuild.</summary>
    public bool CanRecord;

    /// <summary>Whether this console breaks hulls.</summary>
    public bool CanBreak;

    /// <summary>Whether the ship in the berth may be broken here.</summary>
    public bool Breakable;

    /// <summary>Localized reason the ship in the berth can't be broken, or null.</summary>
    public string? BreakRefusal;

    /// <summary>Whose the ship in the berth is, localized, on a console that breaks hulls; null for no ship.</summary>
    public string? ShipOwner;

    /// <summary>Whole minutes since a player was last aboard the ship, or null when none was seen aboard.</summary>
    public int? MinutesEmpty;

    /// <summary>Whether the running job breaks the ship.</summary>
    public bool Breaking;

    /// <summary>Materials breaking the ship would recover, within what is left of its caps.</summary>
    public Dictionary<string, int> BreakYield = new();

    /// <summary>Whether this console is a chop shop: it breaks hulls and sells no work.</summary>
    public bool BreakOnly;

    /// <summary>Thalers a chop shop pays for breaking the whole ship.</summary>
    public int BreakCash;

    /// <summary>Whether breaking the ship posts a warrant, unless its deed is in the breaker's name.</summary>
    public bool BreakWarrant;

    /// <summary>Whether the console's berth lights are on.</summary>
    public bool BerthLightsOn;

    /// <summary>Grid the berth stands on; the berth plot draws in its frame.</summary>
    public NetEntity? Station;

    /// <summary>Berth console whose linked cranes the berth plot draws.</summary>
    public NetEntity? BerthConsole;

    /// <summary>Name of the berth shown on the plot, or null when there is no berth.</summary>
    public string? BerthLabel;

    /// <summary>Berth work area in the station grid's frame.</summary>
    public Box2 BerthArea;

    /// <summary>Direction from the berth's centre toward its mouth, in the station grid's frame.</summary>
    public Vector2 Approach;

    /// <summary>Ship in or booked to the berth.</summary>
    public NetEntity? Ship;

    /// <summary>Outstanding work on the ship, in the ship's frame, at most <see cref="MaxMarks"/>.</summary>
    public List<WGDrydockPlotMark> Marks = new();

    /// <summary>
    /// The viewer's own prices, when the state was built for one viewer; null in a console's shared state, whose
    /// viewers are each sent a <see cref="WGDrydockQuoteMessage"/>. The prices above are the usual ones.
    /// </summary>
    public WGDrydockQuote? Quote;

    /// <summary>Most work marks sent to the berth plot.</summary>
    public const int MaxMarks = 512;
}

/// <summary>What one viewer pays for the work a drydock console offers, under a commanded ship's price rules.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockQuote
{
    /// <summary>The viewer's price for the next repair.</summary>
    public int RepairPrice;

    /// <summary>The viewer's price for cleaning the Drift out of the berthed hull.</summary>
    public int CleanDriftPrice;

    /// <summary>The viewer's price for each refit line's next tier, by refit id.</summary>
    public Dictionary<string, int> RefitPrices = new();

    /// <summary>
    /// The viewer's price for each tier a refit line, or one side of it (<see cref="WGRefitSideOrder"/>), can be bought to,
    /// by <see cref="RefitKey"/>.
    /// </summary>
    public Dictionary<string, int> RefitTierPrices = new();

    /// <summary>Key for one tier of a refit line in <see cref="RefitTierPrices"/>.</summary>
    public static string RefitKey(string refit, int tier)
    {
        return $"{refit}#{tier}";
    }

    /// <summary>The viewer's price to fit each module, by module id.</summary>
    public Dictionary<string, int> ModulePrices = new();
}

/// <summary>Sent to one viewer of a drydock console with their own prices, which its shared state can't carry.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockQuoteMessage(WGDrydockQuote quote) : BoundUserInterfaceMessage
{
    /// <summary>The viewer's prices.</summary>
    public readonly WGDrydockQuote Quote = quote;
}

/// <summary>Sent by a console window once it is open, for the viewer's own prices.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockQuoteRequestMessage : BoundUserInterfaceMessage;

/// <summary>How many of one item the parts silos hold, by prototype and name, since salvaged flatpacks differ only by name.</summary>
[Serializable, NetSerializable]
public readonly record struct WGDrydockStoredPart(string Prototype, string Name, int Count);

/// <summary>What a berth plot mark shows.</summary>
[Serializable, NetSerializable]
public enum WGDrydockMarkKind : byte
{
    Tile,
    Part,
    Damage,
    Refit,
}

/// <summary>One piece of outstanding work on the berth plot, in the ship's frame.</summary>
[Serializable, NetSerializable]
public readonly record struct WGDrydockPlotMark(Vector2 Position, WGDrydockMarkKind Kind);

/// <summary>
/// One refit line in the console state.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockUpgradeEntry
{
    /// <summary>Refit prototype id.</summary>
    public string Id = string.Empty;

    /// <summary>Localized name.</summary>
    public string Name = string.Empty;

    /// <summary>Localized phrase in place of "to Mk N" on the keys, or null.</summary>
    public string? Mark;

    /// <summary>Localized text in place of the lamp numeral, or null.</summary>
    public string? Lamp;

    /// <summary>Units the refit covers on the berthed ship, such as machine parts.</summary>
    public int Units;

    /// <summary>Tier the ship owns; 0 is none.</summary>
    public int Tier;

    /// <summary>Highest tier of the refit.</summary>
    public int MaxTier;

    /// <summary>Tier the next refit would buy, past any its units already reach; 0 when there is none.</summary>
    public int NextTier;

    /// <summary>Price of the next refit, units the ship owns at its tier restored at the repair share.</summary>
    public int NextPrice;

    /// <summary>What Anvilhold would charge in credits for the next refit, on a console that charges materials (#1291).</summary>
    public int AnvilholdPrice;

    /// <summary>Bill of the next refit when paying with materials.</summary>
    public Dictionary<string, int> NextMaterials = new();

    /// <summary>Parts the next refit takes from the parts silos in place of materials, by prototype.</summary>
    public Dictionary<string, int> NextParts = new();

    /// <summary>Every tier the line can be bought to, from <see cref="NextTier"/> up; the first matches the next refit.</summary>
    public List<WGDrydockRefitStep> Steps = new();
}

/// <summary>What buying a refit line straight to one tier costs.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockRefitStep
{
    /// <summary>Tier bought.</summary>
    public int Tier;

    /// <summary>Price, before any price rule.</summary>
    public int Price;

    /// <summary>What Anvilhold would charge in credits, on a console that charges materials.</summary>
    public int AnvilholdPrice;

    /// <summary>Bill when paying with materials.</summary>
    public Dictionary<string, int> Materials = new();

    /// <summary>Parts taken from the parts silos in place of materials, by prototype.</summary>
    public Dictionary<string, int> Parts = new();

    /// <summary>For hull plating, what buying the tier for each side of the ship comes to; empty for other lines.</summary>
    public List<WGDrydockSideEntry> Sides = new();
}

/// <summary>One ship module the console fits; its name, description and icon come from its prototype.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockModuleEntry
{
    /// <summary>Module prototype id.</summary>
    public string Id = string.Empty;

    /// <summary>Price of fitting it, before any price rule.</summary>
    public int Price;

    /// <summary>Bill of fitting it when paying with materials.</summary>
    public Dictionary<string, int> Materials = new();

    /// <summary>Whether the berthed ship carries the kit a researched module needs.</summary>
    public bool KitAboard;
}

/// <summary>
/// A berth console's work message. A drydock terminal names the berth it sends it for; the console itself leaves it
/// null.
/// </summary>
[Serializable, NetSerializable]
public abstract class WGDrydockBerthMessage : BoundUserInterfaceMessage
{
    /// <summary>The berth console a terminal sends this for, or null at the console.</summary>
    public NetEntity? Berth;
}

/// <summary>
/// Starts a repair on the berthed ship, or books one through a dockmaster.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockRepairMessage : WGDrydockBerthMessage;

/// <summary>
/// Cleans the Drift soaked into the berthed ship's hull.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockCleanDriftMessage : WGDrydockBerthMessage;

/// <summary>
/// Records the berthed ship's current fit in its repair record: the first asks the price, the next one pays it.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockRecordMessage : WGDrydockBerthMessage;

/// <summary>
/// Starts breaking up the berthed ship.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockBreakMessage : WGDrydockBerthMessage;

/// <summary>
/// Turns the console's berth lights on or off.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockToggleBerthLightsMessage : WGDrydockBerthMessage;

/// <summary>
/// Cancels the booking held for the caller's ship.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockCancelBookingMessage : BoundUserInterfaceMessage;

/// <summary>
/// Starts or books a refit line up to a tier, or fits a module.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockUpgradeMessage(string upgrade, int tier = 0) : WGDrydockBerthMessage
{
    /// <summary>Refit prototype id, a side order for one, or a module fitting key.</summary>
    public string Upgrade = upgrade;

    /// <summary>Refit tier to buy; 0 is the next one.</summary>
    public int Tier = tier;
}

/// <summary>
/// Empties one of the berthed ship's module slots, free and at once.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDrydockRemoveModuleMessage(int slot) : WGDrydockBerthMessage
{
    /// <summary>Slot index, from 0.</summary>
    public int Slot = slot;
}
