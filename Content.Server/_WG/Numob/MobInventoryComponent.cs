using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Arms a mob from its loot or weapon kit and handles its ammo, spares and reloads.</summary>
[RegisterComponent]
public sealed partial class MobInventoryComponent : Component
{
    /// <summary>The slots searched in order for the worn item that names the mob's weapon kit.</summary>
    [DataField]
    public List<string> MarkerSlots = new() { "gloves", "neck" };

    /// <summary>Slots that hold spare magazines, in order.</summary>
    [DataField]
    public List<string> SpareSlots = new() { "pocket1", "pocket2" };

    /// <summary>Names of the built-in gun components removed while the mob holds a weapon.</summary>
    [DataField]
    public List<string> Remove = new();

    /// <summary>Worn slots whose loot bundles are rolled into the mob's loot.</summary>
    [DataField]
    public List<string> LootSlots = new();

    /// <summary>Bag spawned into each slot, holding the loot rolled for that slot if any.</summary>
    [DataField]
    public Dictionary<string, EntProtoId> Bags = new();

    /// <summary>Worn slots whose storage takes spares and the sidearm, after the bags made from loot bundles.</summary>
    [DataField]
    public List<string> StowSlots = new() { "back", "belt" };

    /// <summary>Guns in the mob's loot that it never takes in hand.</summary>
    [DataField]
    public List<EntProtoId> SkipGuns = new();

    /// <summary>Spare magazines given with a gun taken from the mob's loot.</summary>
    [DataField]
    public int MagazineSpares = 2;

    /// <summary>Spare loose rounds given with a gun from the mob's loot that is loaded round by round.</summary>
    [DataField]
    public int RoundSpares = 8;

    /// <summary>Items put in the mob's bags when it is armed, such as bandages.</summary>
    [DataField]
    public List<MobSupply> Supplies = new();

    /// <summary>Longest time the mob leaves its gun put away to free both hands before it fetches one again.</summary>
    [DataField]
    public TimeSpan GunAwayTime = TimeSpan.FromSeconds(30);

    /// <summary>Until when the mob has its gun put away on purpose, so it does not go and fetch one.</summary>
    public TimeSpan GunAwayUntil;

    /// <summary>More items for the bags, set by a trait that adds to another trait's supplies.</summary>
    [DataField]
    public List<MobSupply> ExtraSupplies = new();

    /// <summary>Time a reload takes.</summary>
    [DataField]
    public TimeSpan ReloadTime = TimeSpan.FromSeconds(1.5);

    /// <summary>Time each loose round takes to load.</summary>
    [DataField]
    public TimeSpan RoundTime = TimeSpan.FromSeconds(0.4);

    /// <summary>How close ammo or an ammo box must be for the mob to use it.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>
    /// Never runs dry: an empty gun with no ammo found is filled back up where it stands, its own store or the magazine
    /// in it, after the usual reload time.
    /// </summary>
    [DataField]
    public bool Bottomless;

    /// <summary>Share of the magazine at or below which the mob reloads early, or 0 to never.</summary>
    [DataField]
    public float EarlyReload;

    /// <summary>Early reload share used while the mob's line of fire is blocked.</summary>
    [DataField]
    public float BlockedReload = 0.75f;

    /// <summary>Seconds with an empty gun after which the mob reloads whatever its position.</summary>
    [DataField]
    public float ReloadAnyway = 2.5f;

    /// <summary>
    /// Equipment slots the mob draws a weapon from and holsters it back into, the preferred one first: a gun there
    /// beats a gun elsewhere. Empty for a mob that only fights with what it holds.
    /// </summary>
    [DataField]
    public List<string> DrawSlots = new();

    /// <summary>An unarmed mob looks for a gun before a melee weapon, even one that never had a gun.</summary>
    [DataField]
    public bool PrefersGuns;

    /// <summary>The weapon the mob drew and holds, until it is holstered or leaves its hands.</summary>
    [ViewVariables]
    public EntityUid? Drawn;

    /// <summary>The slot <see cref="Drawn"/> came from, or null for a weapon drawn where it was held.</summary>
    [ViewVariables]
    public string? HolsterSlot;

    /// <summary>
    /// Share of the most ammo the mob has had at or below which it is low and stops spending rounds freely.
    /// </summary>
    [DataField]
    public float LowAmmo = 0.5f;

    /// <summary>
    /// Share of the most ammo the mob has had at or below which it only takes shots that are likely to hit.
    /// </summary>
    [DataField]
    public float LastAmmo = 0.2f;

    /// <summary>Time a mob short of ammo waits after finding none to fetch before it looks again.</summary>
    [DataField]
    public TimeSpan RestockCooldown = TimeSpan.FromSeconds(10);

    /// <summary>When the mob next looks for ammo to fetch.</summary>
    [ViewVariables]
    public TimeSpan NextRestock;

    /// <summary>
    /// Ammo state at or past which a mob in a fight refills from an ammo box before its gun is empty.
    /// </summary>
    [DataField]
    public MobAmmoState RefillAt = MobAmmoState.Last;

    /// <summary>When a mob with no fight on next looks for an ammo box to fill up from.</summary>
    [ViewVariables]
    public TimeSpan NextTopUp;

    /// <summary>The magazine or gun the mob last used an ammo box on, and the rounds it held then.</summary>
    [ViewVariables]
    public EntityUid? RefillTarget;

    [ViewVariables]
    public int RefillAmmo;

    /// <summary>The gun the mob put away, in a bag or at its feet.</summary>
    [ViewVariables]
    public EntityUid? StowedGun;

    /// <summary>The gun put away for an item that needs both hands, which the mob takes back after.</summary>
    [ViewVariables]
    public EntityUid? AwayGun;

    /// <summary>Rounds in the held gun plus the rounds carried for it, as of the last count.</summary>
    [ViewVariables]
    public int Reserve;

    /// <summary>The highest <see cref="Reserve"/> counted for the held gun.</summary>
    [ViewVariables]
    public int MostReserve;

    /// <summary>The ammo state from the last count.</summary>
    [ViewVariables]
    public MobAmmoState AmmoState;

    /// <summary>When the ammo is next counted.</summary>
    [ViewVariables]
    public TimeSpan NextReserveCheck;

    /// <summary>When the held gun ran empty, or zero while it has rounds.</summary>
    [ViewVariables]
    public TimeSpan EmptySince;

    /// <summary>The weapon kit the mob was armed from.</summary>
    [ViewVariables]
    public ProtoId<MobWeaponKitPrototype>? Kit;

    /// <summary>True once the mob holds a weapon from its loot or its kit.</summary>
    [ViewVariables]
    public bool Armed;

    /// <summary>True when the held weapon is a gun.</summary>
    [ViewVariables]
    public bool Gunner;

    /// <summary>True once the current reload has loaded the gun.</summary>
    [ViewVariables]
    public bool Loaded;

    /// <summary>When the current reload or loose round finishes.</summary>
    [ViewVariables]
    public TimeSpan ReloadAt;

    /// <summary>When the mob next checks whether an ally is reloading.</summary>
    [ViewVariables]
    public TimeSpan NextEarlyCheck;

    /// <summary>True when no ally was reloading at the last check.</summary>
    [ViewVariables]
    public bool EarlyClear;

    /// <summary>Items that did not fit anywhere, spawned when the mob is downed or dies.</summary>
    [ViewVariables]
    public List<EntProtoId> Overflow = new();
}

/// <summary>An item a mob starts with in its bags.</summary>
[DataDefinition]
public sealed partial class MobSupply
{
    /// <summary>The item.</summary>
    [DataField(required: true)]
    public EntProtoId Id;

    /// <summary>How many the mob gets.</summary>
    [DataField]
    public int Amount = 1;

    /// <summary>The chance of each one, from 0 to 1.</summary>
    [DataField]
    public float Chance = 1f;
}
