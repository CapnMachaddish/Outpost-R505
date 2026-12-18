using Content.Shared.Item;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Content.Shared.Wieldable;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Arms mobs from kits and loot on spawn (Kit), answers gun state (Guns), finds ammo and reloads (Reload) and
/// handles held items and stowing (Hands). The gun and hand primitives work on any mob, with or without the component.
/// </summary>
public sealed partial class MobInventorySystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobAimSystem _aim = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private MobCoverSystem _cover = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobItemUseSystem _items = default!;
    [Dependency] private MobSquadSystem _squad = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVerbSystem _verbs = default!;
    [Dependency] private SharedWieldableSystem _wield = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    /// <summary>The item slot a gun takes its magazine in.</summary>
    public const string MagazineSlot = "gun_magazine";

    private const string ChamberSlot = "gun_chamber";
    private const float InhandRange = 0.6f;

    private readonly HashSet<string> _inhand = new();
    private readonly HashSet<Entity<ItemComponent>> _dropped = new();

    private static readonly EntityWhitelist GunWhitelist = new() { Components = new[] { "Gun" } };

    private readonly Dictionary<string, MobWeaponKitPrototype> _kits = new();
    private readonly Dictionary<string, MobWeaponKitPrototype> _mobKits = new();
    private readonly List<EntityUid> _pending = new();
    private readonly List<EntityUid> _bags = new();
    private readonly List<(string Slot, EntityUid Bundle, List<string> Rolled)> _loot = new();
    private readonly List<(EntProtoId Id, float Prob)> _listed = new();
    private readonly List<(EntProtoId Id, int Bag)> _rolled = new();
    private readonly List<EntityUid> _grips = new();

    private static readonly TimeSpan EarlyInterval = TimeSpan.FromSeconds(1);

    private readonly EntityWhitelist _boxes = new() { Components = new[] { "BallisticAmmoProvider" } };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobInventoryComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MobInventoryComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MobInventoryComponent, MobActivatedEvent>(OnActivated);
        SubscribeLocalEvent<CartridgeAmmoComponent, MobItemCandidateEvent>(OnCartridgeCandidate);
        SubscribeLocalEvent<BallisticAmmoProviderComponent, MobItemCandidateEvent>(OnBallisticCandidate);
        SubscribeLocalEvent<GunComponent, MobItemCandidateEvent>(OnGunCandidate);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        LoadKits();
    }

    /// <summary>A kit mob numob takes for the first time swaps its built-in gun for its kit gun.</summary>
    private void OnActivated(Entity<MobInventoryComponent> ent, ref MobActivatedEvent args)
    {
        if (args.First)
            Rearm(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pending.Count == 0)
            return;

        foreach (var uid in _pending)
        {
            if (!TryComp<MobInventoryComponent>(uid, out var comp))
                continue;

            Equip((uid, comp));

            // Numob went off before the kit came: the mob keeps its items but gets its built-in gun back.
            if (!TryComp<NumobComponent>(uid, out var ai) || !ai.Live)
                RestoreBuiltIn((uid, comp));
        }

        _pending.Clear();
    }
}
