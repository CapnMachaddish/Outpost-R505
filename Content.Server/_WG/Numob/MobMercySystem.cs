using Content.Server.Storage.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Lock;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Picks the downed foe a merciful mob disarms and cuffs, remembers which foes were shown mercy and which threw it
/// away, and brings taken weapons to an armoury.
/// </summary>
public sealed partial class MobMercySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityStorageSystem _entityStorage = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private MobInventorySystem _mobInventory = default!;
    [Dependency] private MobItemUseSystem _items = default!;
    [Dependency] private MobLootSystem _loot = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobSupplySystem _supply = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const int Depth = 2;
    private const int SweepAt = 256;

    /// <summary>Foes shown mercy, each with the factions that gave it.</summary>
    private readonly Dictionary<EntityUid, HashSet<string>> _given = new();

    /// <summary>Foes that attacked after mercy, each with the factions that no longer heal it.</summary>
    private readonly Dictionary<EntityUid, HashSet<string>> _unforgiven = new();

    private readonly HashSet<Entity<MobStateComponent>> _found = new();
    private readonly HashSet<Entity<ItemComponent>> _loose = new();

    private EntityQuery<MobMercyComponent> _mercyQuery;
    private EntityQuery<CuffableComponent> _cuffQuery;

    public override void Initialize()
    {
        base.Initialize();
        _mercyQuery = GetEntityQuery<MobMercyComponent>();
        _cuffQuery = GetEntityQuery<CuffableComponent>();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _given.Clear();
        _unforgiven.Clear();
    }

    /// <summary>
    /// Whether the mob leaves the hostile alone: its side showed it mercy and it has not attacked since, or it is
    /// cuffed.
    /// </summary>
    public bool Spares(EntityUid uid, EntityUid other)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp))
            return false;

        if (_given.TryGetValue(other, out var keys) && Key(uid) is { } key && keys.Contains(key))
            return true;

        return _cuffQuery.TryGetComponent(other, out var cuffable)
            && cuffable.CuffedHandCount > 0
            && _whitelist.IsWhitelistPass(comp.Foes, other);
    }

    /// <summary>Ends the mercy of an attacker that hurt a mob of the side that gave it, for good.</summary>
    public void OnHit(EntityUid victim, EntityUid attacker)
    {
        if (!_given.TryGetValue(attacker, out var keys) || Key(victim) is not { } key || !keys.Remove(key))
            return;

        if (keys.Count == 0)
            _given.Remove(attacker);

        if (!_unforgiven.TryGetValue(attacker, out var lost))
            _unforgiven[attacker] = lost = new HashSet<string>();

        lost.Add(key);
        _ai.Log(victim, MobDecisionKind.MercyBroken, _transform.GetMapCoordinates(attacker));
    }

    /// <summary>
    /// Whether the mob heals this downed foe now: it is calm, the foe has not thrown mercy away, and nothing is left
    /// to take off it or cuff first.
    /// </summary>
    public bool IsPatient(EntityUid uid, EntityUid other)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp))
            return false;

        // A foe still to disarm or cuff comes before the healing of any other.
        Look((uid, comp));
        return comp.Foe == null
            && _mobInventory.IsCalm(uid)
            && IsFoe(uid, comp, other)
            && !(_unforgiven.TryGetValue(other, out var lost) && Key(uid) is { } key && lost.Contains(key))
            && !(TryComp<MobItemUseComponent>(uid, out var use)
                && IsDown(other, out var dead)
                && Pending((uid, comp), use, other, dead, out _));
    }

    /// <summary>Shows the foe mercy on behalf of the mob's side, unless it threw that away before.</summary>
    public void Give(EntityUid uid, EntityUid foe)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp)
            || !IsFoe(uid, comp, foe)
            || Key(uid) is not { } key
            || _unforgiven.TryGetValue(foe, out var lost) && lost.Contains(key))
            return;

        if (_given.Count >= SweepAt)
            Sweep(_given);

        if (_unforgiven.Count >= SweepAt)
            Sweep(_unforgiven);

        if (!_given.TryGetValue(foe, out var keys))
            _given[foe] = keys = new HashSet<string>();

        if (keys.Add(key))
            _ai.Log(uid, MobDecisionKind.Mercy, _transform.GetMapCoordinates(foe));
    }

    private void Sweep(Dictionary<EntityUid, HashSet<string>> list)
    {
        foreach (var uid in list.Keys)
        {
            if (!Exists(uid))
                list.Remove(uid);
        }
    }

    /// <summary>
    /// Whether the mob has a downed foe to disarm or cuff, with or without cuffs for it as asked. Rate limited.
    /// </summary>
    public bool CanSubdue(EntityUid uid, bool cuffs)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp))
            return false;

        Look((uid, comp));
        return comp.Foe != null && comp.CuffItem != null == cuffs && !InSeekGap(comp, comp.Foe);
    }

    /// <summary>Whether the last start for this foe or armoury is too recent for another one.</summary>
    private bool InSeekGap(MobMercyComponent comp, EntityUid? target)
    {
        return comp.Seeking == target && comp.SeekCount > 0 && _timing.CurTime - comp.LastSeek < comp.SeekGap;
    }

    /// <summary>The foe the last look picked, and the cuffs for it when it is to be cuffed.</summary>
    public bool TryGetSubdue(EntityUid uid, out EntityUid foe, out EntityUid? cuffs)
    {
        foe = default;
        cuffs = null;
        if (!_mercyQuery.TryGetComponent(uid, out var comp) || comp.Foe is not { } picked || !Exists(picked))
            return false;

        foe = picked;
        cuffs = comp.CuffItem;
        return true;
    }

    /// <summary>Picks the nearest downed foe in sight that still has a weapon to take or can be cuffed.</summary>
    private void Look(Entity<MobMercyComponent> ent)
    {
        var comp = ent.Comp;
        var now = _timing.CurTime;
        if (now < comp.NextCheck)
            return;

        comp.NextCheck = now + comp.CheckInterval;
        comp.Foe = null;
        comp.CuffItem = null;
        if (!comp.Arrest && !comp.Disarm
            || !_mobState.IsAlive(ent)
            || !_mobInventory.IsCalm(ent)
            || !TryComp<MobItemUseComponent>(ent, out var use))
            return;

        var own = _transform.GetMapCoordinates(ent);
        var best = comp.Range;
        _found.Clear();
        _lookup.GetEntitiesInRange(own, comp.Range, _found);
        foreach (var other in _found)
        {
            if (!IsFoe(ent, comp, other)
                || !IsDown(other, out var dead)
                || comp.GaveUp.TryGetValue(other, out var until) && now < until)
                continue;

            var position = _transform.GetMapCoordinates(other);
            var distance = (position.Position - own.Position).Length();
            if (distance > best
                || !_ai.IsInsideLeash(ent, Transform(other).GridUid, position, true)
                || !_senses.CanSee(own, position)
                || !Pending(ent, use, other, dead, out var cuffs))
                continue;

            best = distance;
            comp.Foe = other;
            comp.CuffItem = cuffs;
        }
    }

    /// <summary>
    /// Whether the foe still has a weapon the mob takes, or can be cuffed with cuffs the mob finds, which are given.
    /// </summary>
    private bool Pending(Entity<MobMercyComponent> ent, MobItemUseComponent use, EntityUid foe, bool dead,
        out EntityUid? cuffs)
    {
        cuffs = null;
        var comp = ent.Comp;
        if (comp.GaveUp.TryGetValue(foe, out var until) && _timing.CurTime < until)
            return false;

        if (comp.Arrest
            && !dead
            && _cuffQuery.TryGetComponent(foe, out var cuffable)
            && !_cuffable.IsCuffed((foe, cuffable))
            && TryComp<HandsComponent>(foe, out var hands)
            && hands.Count > 0
            && _items.TryFindItem((ent, use), comp.Cuffs, true, out var found, false)
            // Cuffs inside storage would send the mob off to open it with the foe still armed.
            && (_items.IsCarried(ent, found) || !_container.IsEntityInContainer(found)))
            cuffs = found;

        return cuffs != null || comp.Disarm && TryFindWeapon(comp, foe, out _);
    }

    /// <summary>
    /// Whether the other is one of the foes the mob has mercy on: of the right kind and of a hostile faction.
    /// </summary>
    private bool IsFoe(EntityUid uid, MobMercyComponent comp, EntityUid other)
    {
        if (other == uid
            || !_whitelist.IsWhitelistPass(comp.Foes, other)
            || !TryComp<NpcFactionMemberComponent>(uid, out var own)
            || !TryComp<NpcFactionMemberComponent>(other, out var theirs))
            return false;

        // Asked from the mob's side, as its senses do, so a faction that is hostile one way only still counts.
        foreach (var faction in theirs.Factions)
        {
            if (_faction.IsFactionHostile(faction, (uid, own)))
                return true;
        }

        return false;
    }

    /// <summary>Whether the body is critical, unconscious or dead.</summary>
    public bool IsDown(EntityUid uid, out bool dead)
    {
        dead = _mobState.IsDead(uid);
        return dead
            || _mobState.IsCritical(uid)
            || TryComp<WolfmedConsciousnessComponent>(uid, out var consciousness)
            && consciousness.State != WolfmedConsciousness.Up;
    }

    /// <summary>The mob's side: the first of its factions by name, as squads use.</summary>
    private string? Key(EntityUid uid)
    {
        if (!TryComp<NpcFactionMemberComponent>(uid, out var member))
            return null;

        string? key = null;
        foreach (var faction in member.Factions)
        {
            if (key == null || string.CompareOrdinal(faction.Id, key) < 0)
                key = faction.Id;
        }

        return key;
    }

    /// <summary>Finds a weapon in the foe's hands, then in what it wears and in the bags it wears.</summary>
    private bool TryFindWeapon(MobMercyComponent comp, EntityUid foe, out EntityUid item)
    {
        foreach (var held in _hands.EnumerateHeld(foe))
        {
            if (!IsWeapon(comp, held))
                continue;

            item = held;
            return true;
        }

        if (_inventory.TryGetContainerSlotEnumerator(foe, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                foreach (var worn in slot.ContainedEntities)
                {
                    if (IsWeapon(comp, worn))
                    {
                        item = worn;
                        return true;
                    }

                    if (TryFindInside(comp, worn, Depth, out item))
                        return true;
                }
            }
        }

        // What it dropped when it went down lies within its reach for when it gets up.
        if (comp.LooseRange > 0f)
        {
            _loose.Clear();
            _lookup.GetEntitiesInRange(Transform(foe).Coordinates, comp.LooseRange, _loose);
            foreach (var loose in _loose)
            {
                if (comp.Left.Contains(loose) || !IsWeapon(comp, loose))
                    continue;

                item = loose;
                return true;
            }
        }

        item = default;
        return false;
    }

    private bool TryFindInside(MobMercyComponent comp, EntityUid uid, int depth, out EntityUid item)
    {
        item = default;
        if (depth <= 0 || !TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var child in container.ContainedEntities)
            {
                if (IsWeapon(comp, child))
                {
                    item = child;
                    return true;
                }

                if (TryFindInside(comp, child, depth - 1, out item))
                    return true;
            }
        }

        return false;
    }

    private bool IsWeapon(MobMercyComponent comp, EntityUid item)
    {
        if (HasComp<VirtualItemComponent>(item) || HasComp<UnremoveableComponent>(item))
            return false;

        return _whitelist.IsWhitelistPass(comp.Weapons, item)
            || comp.MinMeleeDamage > 0f
            && !HasComp<GunComponent>(item)
            && TryComp<MeleeWeaponComponent>(item, out var melee)
            && melee.Damage.GetTotal().Float() >= comp.MinMeleeDamage;
    }

    /// <summary>
    /// Counts a start towards a foe or an armoury. After too many in a row that never reach it the mob gives up on it.
    /// </summary>
    public void NoteSeek(EntityUid uid, EntityUid foe)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp))
            return;

        if (comp.Seeking != foe)
        {
            comp.Seeking = foe;
            comp.SeekCount = 0;
            comp.LastSeek = TimeSpan.Zero;
        }

        var now = _timing.CurTime;
        if (comp.SeekCount > 0 && now - comp.LastSeek < comp.SeekGap)
            return;

        comp.LastSeek = now;
        if (++comp.SeekCount > comp.SeekTries)
            GiveUp(uid, foe);
    }

    /// <summary>Leaves the foe to be healed as it is, or the armoury unused, for the give-up time.</summary>
    public void GiveUp(EntityUid uid, EntityUid foe)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp))
            return;

        comp.Seeking = null;
        if (comp.Armoury == foe)
        {
            comp.Armoury = null;
        }
        else
        {
            comp.Foe = null;
            comp.CuffItem = null;
        }

        comp.GaveUp[foe] = _timing.CurTime + comp.GiveUpTime;
    }

    /// <summary>Starts work on a foe in reach, which shows it mercy.</summary>
    public void Begin(EntityUid uid, EntityUid foe)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp))
            return;

        comp.Seeking = null;
        comp.Pending = null;
        comp.Tries = 0;
        Give(uid, foe);
    }

    /// <summary>
    /// Takes the foe's weapons one at a time, each after as long as a strip of it lasts. True while there is one
    /// left to take.
    /// </summary>
    public bool Disarm(EntityUid uid, EntityUid foe)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp) || !comp.Disarm)
            return false;

        var now = _timing.CurTime;
        if (comp.Pending is { } pending)
        {
            if (now < comp.NextTake)
                return true;

            comp.Pending = null;
            // What the foe holds changed while the mob worked: the take starts over on the new weapon.
            if (!TryFindWeapon(comp, foe, out var current) || current != pending)
                return true;

            if (_mobInventory.TakeInto(uid, pending))
            {
                comp.Taken.Add(pending);
            }
            else
            {
                // No bag takes it, so it lands at the mob's feet, out of the foe's hands.
                _mobInventory.Unstow(pending);
                _transform.DropNextTo(pending, uid);
                comp.Left.RemoveWhere(left => !Exists(left));
                comp.Left.Add(pending);
            }

            return true;
        }

        if (!TryFindWeapon(comp, foe, out var item))
            return false;

        comp.Pending = item;
        comp.NextTake = now + (_container.IsEntityInContainer(item)
            ? _loot.StripTime(uid, foe, item, comp.TakeInterval)
            : comp.TakeInterval);
        _ai.Log(uid, MobDecisionKind.Disarm, _transform.GetMapCoordinates(foe));
        return true;
    }

    /// <summary>Whether the foe's hands are bound.</summary>
    public bool IsCuffed(EntityUid foe)
    {
        return _cuffQuery.TryGetComponent(foe, out var cuffable) && _cuffable.IsCuffed((foe, cuffable));
    }

    /// <summary>
    /// Clicks the held cuffs on the foe, the way a player cuffs someone. False once the mob has tried too often.
    /// </summary>
    public bool Cuff(EntityUid uid, EntityUid foe, EntityUid cuffs)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp)
            || ++comp.Tries > comp.CuffTries
            || !_hands.IsHolding(uid, cuffs, out var hand))
            return false;

        _hands.TrySetActiveHand(uid, hand.Name);
        _ai.Log(uid, MobDecisionKind.Cuff, _transform.GetMapCoordinates(foe));
        _interaction.InteractUsing(uid, cuffs, foe, Transform(foe).Coordinates);
        return true;
    }

    /// <summary>Ends the work on a foe: puts unused cuffs away and readies the gun.</summary>
    public void End(EntityUid uid, EntityUid? cuffs)
    {
        if (_mercyQuery.TryGetComponent(uid, out var comp))
        {
            comp.Pending = null;
            comp.NextCheck = TimeSpan.Zero;
        }

        if (cuffs is { } item && Exists(item) && _hands.IsHolding(uid, item, out _))
            _mobInventory.StowHeld(uid, item);

        _mobInventory.TakeGunBack(uid);
        if (_mobInventory.TryGetHeldGun(uid, out var gun))
            _mobInventory.Ready(uid, gun);
    }

    /// <summary>
    /// Whether the calm mob carries weapons it took and its home grid has an armoury for them. Rate limited.
    /// </summary>
    public bool CanStash(EntityUid uid)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp) || comp.Taken.Count == 0 || !_mobInventory.IsCalm(uid))
            return false;

        var now = _timing.CurTime;
        if (now >= comp.NextStash)
        {
            comp.NextStash = now + comp.StashInterval;
            comp.Taken.RemoveWhere(item => !_items.IsCarried(uid, item));
            comp.Armoury = comp.Taken.Count > 0 ? FindArmoury(uid, comp) : null;
        }

        return comp.Armoury != null && !InSeekGap(comp, comp.Armoury);
    }

    /// <summary>The nearest marked storage on the mob's home grid, or its own grid, that it may use.</summary>
    private EntityUid? FindArmoury(EntityUid uid, MobMercyComponent comp)
    {
        var home = TryComp<MobLeashComponent>(uid, out var leash) && leash.HomeGrid != null
            ? leash.HomeGrid
            : Transform(uid).GridUid;
        if (home == null)
            return null;

        var own = _transform.GetMapCoordinates(uid);
        var now = _timing.CurTime;
        var nearest = float.MaxValue;
        EntityUid? found = null;
        foreach (var point in _supply.GetPoints(home.Value))
        {
            if (!HasComp<MobArmouryComponent>(point)
                || comp.GaveUp.TryGetValue(point, out var until) && now < until
                || !TryComp(point, out TransformComponent? xform)
                || xform.GridUid != home
                || !_supply.IsPoint(point, xform)
                || !_supply.MayUse(uid, point))
                continue;

            var position = _transform.GetMapCoordinates(point, xform);
            var distance = (position.Position - own.Position).Length();
            if (position.MapId != own.MapId || distance >= nearest || !_ai.CanReach(uid, position))
                continue;

            nearest = distance;
            found = point;
        }

        return found;
    }

    /// <summary>Where the mob goes to put its taken weapons away.</summary>
    public bool TryGetArmoury(EntityUid uid, out EntityUid point, out EntityCoordinates coordinates)
    {
        point = default;
        coordinates = default;
        if (!_mercyQuery.TryGetComponent(uid, out var comp) || comp.Armoury is not { } armoury || !Exists(armoury))
            return false;

        point = armoury;
        coordinates = Transform(armoury).Coordinates;
        return true;
    }

    /// <summary>
    /// Puts every weapon the mob took into the armoury in reach: a locker is unlocked, opened, filled, closed and
    /// locked again, other storage takes them one by one. What does not fit stays next to it.
    /// </summary>
    public bool Stash(EntityUid uid, EntityUid point)
    {
        if (!_mercyQuery.TryGetComponent(uid, out var comp)
            || !Exists(point)
            || !_interaction.InRangeUnobstructed(uid, point))
            return false;

        var wasLocked = _supply.IsLocked(point);
        if (wasLocked)
            _lock.Unlock(point, uid);

        var locker = TryComp<EntityStorageComponent>(point, out var closet);
        if (locker && !closet!.Open && !_entityStorage.TryOpenStorage(uid, point, true))
        {
            if (wasLocked)
                _lock.Lock(point, uid);

            return false;
        }

        foreach (var item in comp.Taken)
        {
            if (!_items.IsCarried(uid, item))
                continue;

            _mobInventory.Unstow(item);
            if (locker || !HasComp<StorageComponent>(point) || !_storage.Insert(point, item, out _, user: uid))
                _transform.DropNextTo(item, point);
        }

        // Closing takes in what lies next to it, so a locker found open is closed too.
        if (locker)
            _entityStorage.TryCloseStorage(point);

        if (wasLocked)
            _lock.Lock(point, uid);

        comp.Taken.Clear();
        comp.Armoury = null;
        comp.Seeking = null;
        _ai.Log(uid, MobDecisionKind.Stash, _transform.GetMapCoordinates(point));
        return true;
    }
}
