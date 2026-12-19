using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.NPC.Systems;
using Content.Shared.Chat;
using Content.Shared.Explosion.Components;
using Content.Shared.Explosion.Components.OnTrigger;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Grenades for every numob mob, crew included: the answer to a hostile holding a corner. A mob that knows where a
/// hostile is but cannot see it throws a grenade it carries to a spot it can reach that has a clear line to the
/// hostile, shouting first so a player can react. It cooks it for the time its family gives, but never so long that
/// less than the rules' fuse is left when it lands, never throws with anyone it spares in the way or the blast,
/// looks again before letting go, and keeps the hunt off the hostile until it has gone off. Traits set whether it
/// throws, its cook time and whether a downed ally holds a throw back (<see cref="MobGrenadeComponent"/>); modules add
/// rules of their own through <see cref="MobGrenadeAttemptEvent"/>, <see cref="MobGrenadeTargetsEvent"/> and
/// <see cref="MobGrenadeSpareEvent"/>.
/// </summary>
public sealed partial class MobGrenadeSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobInventorySystem _mobInventory = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobWindowCareSystem _windowCare = default!;
    [Dependency] private NPCCombatSystem _npcCombat = default!;
    [Dependency] private MobOverwatchSystem _overwatch = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private SharedWieldableSystem _wieldable = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>Lines shouted before a grenade that explodes, by a mob with no grenade bark of its own.</summary>
    private static readonly LocId[] FragLines =
        { "wg-numob-grenade-frag-1", "wg-numob-grenade-frag-2", "wg-numob-grenade-frag-3" };

    /// <summary>Lines shouted before any other grenade.</summary>
    private static readonly LocId[] OtherLines = { "wg-numob-grenade-1", "wg-numob-grenade-2" };

    /// <summary>How long a mob that found nowhere to throw waits before looking again.</summary>
    private static readonly TimeSpan RetryGap = TimeSpan.FromSeconds(2);

    /// <summary>How long after its throw time a grenade still in hand is thrown by the safety sweep.</summary>
    private static readonly TimeSpan ThrowGrace = TimeSpan.FromSeconds(0.5);

    /// <summary>Within this of the thrower's line a mob the throw spares is in the grenade's way.</summary>
    private const float LineClearance = 0.75f;

    /// <summary>When each group may next throw.</summary>
    private readonly Dictionary<MobGroupKey, TimeSpan> _cooldowns = new();

    /// <summary>When each mob may next look for somewhere to throw.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _nextTry = new();

    /// <summary>Hostiles a grenade is about to go off beside, and until when nobody goes after them.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _blastHolds = new();

    private readonly HashSet<Entity<MobStateComponent>> _mobsNear = new();
    private readonly List<Vector2> _spared = new();
    private readonly List<MobGrenadeTarget> _targets = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _cooldowns.Clear();
            _nextTry.Clear();
            _blastHolds.Clear();
        });
    }

    /// <summary>Whether a grenade is about to go off beside the hostile, so nobody should go after it yet.</summary>
    public bool BlastHeld(EntityUid target)
    {
        return _blastHolds.TryGetValue(target, out var until) && _timing.CurTime < until;
    }

    /// <summary>
    /// Finds a grenade the mob carries, or takes <paramref name="grenade"/>, the hostile to throw it at and where it
    /// should land. False when the mob may not throw now or there is nowhere safe that reaches a hostile.
    /// </summary>
    public bool TryPlan(EntityUid uid, MobGrenadeRules rules, out EntityUid grenade, out MobGrenadeTarget target,
        out EntityCoordinates at, EntityUid? preferred = null, EntityUid? grenadeItem = null)
    {
        grenade = default;
        target = default;
        at = default;
        var now = _timing.CurTime;
        if (_nextTry.TryGetValue(uid, out var next) && now < next
            || !MayThrow(uid, out _, out var group)
            || Transform(uid).GridUid is not { } grid
            || OnCooldown(group, now))
            return false;

        // Taking one up off the floor frees a hand of itself; one already in hand needs none.
        if (grenadeItem is { } given)
        {
            if (!IsGrenade(given))
                return false;
            grenade = given;
        }
        else if (FindGrenade(uid, out var carried, out var slot) && (slot == null || HasThrowingHand(uid)))
            grenade = carried.Value;
        else
            return false;

        _targets.Clear();
        var ev = new MobGrenadeTargetsEvent(rules, preferred, _targets);
        RaiseLocalEvent(uid, ref ev);
        if (!ev.Handled)
            DefaultTargets(uid, rules, preferred, now);

        foreach (var candidate in _targets)
        {
            if (!Worth(uid, candidate, grid, rules) || !TryFindLanding(uid, candidate, grenade, rules, out at))
                continue;

            target = candidate;
            return true;
        }

        _nextTry[uid] = now + RetryGap;
        return false;
    }

    /// <summary>
    /// Whether the mob may throw at all now, what its traits and modules say about the throw, and the group whose
    /// throws share a cooldown: its <see cref="MobGroupKey"/>. A mob in no group is a group of its own.
    /// </summary>
    private bool MayThrow(EntityUid uid, out MobGrenadeAttemptEvent attempt, out MobGroupKey group)
    {
        attempt = new MobGrenadeAttemptEvent();
        group = default;
        if (HasComp<ActorComponent>(uid) || HasComp<MobArmedGrenadeComponent>(uid) || !_mobs.IsAlive(uid)
            || !_npcCombat.CanNpcShoot(uid))
            return false;

        if (TryComp<MobGrenadeComponent>(uid, out var config))
        {
            if (!config.Enabled || config.NeedsWeapon && !_mobInventory.HasWeapon(uid))
                return false;

            attempt.CookTime = config.CookTime;
        }

        RaiseLocalEvent(uid, ref attempt);
        group = _groups.TryGetKey(uid, out var key)
            ? key
            : new MobGroupKey(Transform(uid).GridUid ?? EntityUid.Invalid, uid.ToString());

        return !attempt.Cancelled;
    }

    private bool OnCooldown(MobGroupKey group, TimeSpan now)
    {
        return _cooldowns.TryGetValue(group, out var ready) && now < ready;
    }

    /// <summary>
    /// Numob's own pick, for a mob that uses items: its hostile, or the one the plan names, then the held hostile it
    /// covers under overwatch, each once it has been out of sight for the rules' time, at the spot it was last seen.
    /// </summary>
    private void DefaultTargets(EntityUid uid, MobGrenadeRules rules, EntityUid? preferred, TimeSpan now)
    {
        if (!HasComp<MobItemUseComponent>(uid) || _senses.Sense(uid) is not { } senses)
            return;

        if (preferred is { } named && named != senses.Hostile)
            AddUnseen(uid, named, rules, now);
        else if (senses is { Hostile: { } hostile, HostileVisible: false }
                 && senses.LastSeen > TimeSpan.Zero
                 && (now - senses.LastSeen).TotalSeconds >= rules.MinUnseen)
            _targets.Add(new MobGrenadeTarget(hostile, _ai.ToMap(senses.LastSeenPosition)));

        if ((_overwatch.Covering(uid) ?? _overwatch.PickTarget(uid)) is { } held)
            AddUnseen(uid, held, rules, now);
    }

    /// <summary>Adds a hostile the mob knows but has not seen, or noticed, for the rules' time, where it last saw it.</summary>
    private void AddUnseen(EntityUid uid, EntityUid hostile, MobGrenadeRules rules, TimeSpan now)
    {
        foreach (var listed in _targets)
        {
            if (listed.Uid == hostile)
                return;
        }

        if (_senses.GetKnown(uid, hostile) is not { Visible: false } known)
            return;

        var since = known.LastSeen > known.NoticedAt ? known.LastSeen : known.NoticedAt;
        var at = known.SeenPosition.IsValid(EntityManager) ? known.SeenPosition : known.Position;
        if (since <= TimeSpan.Zero || (now - since).TotalSeconds < rules.MinUnseen || !at.IsValid(EntityManager))
            return;

        _targets.Add(new MobGrenadeTarget(hostile, _xform.ToMapCoordinates(at)));
    }

    /// <summary>Whether a hostile is worth a grenade: on the thrower's grid, near, standing and no grenade on its way.</summary>
    private bool Worth(EntityUid uid, MobGrenadeTarget target, EntityUid grid, MobGrenadeRules rules)
    {
        if (TerminatingOrDeleted(target.Uid) || !_mobs.IsAlive(target.Uid) || BlastHeld(target.Uid)
            || !_maps.TryFindGridAt(target.Position, out var there, out _) || there != grid)
            return false;

        var from = _xform.GetMapCoordinates(uid);
        return from.MapId == target.Position.MapId
            && Vector2.Distance(from.Position, target.Position.Position) <= rules.HostileRange;
    }

    /// <summary>
    /// The tile nearest the hostile that the mob can throw to and that has a clear line to the hostile, so the blast
    /// reaches round the corner the throw cannot. It must lie outside the mob's own blast, spare everyone it spares,
    /// and leave at least <see cref="MobGrenadeRules.MinFuse"/> on the fuse when it lands.
    /// </summary>
    private bool TryFindLanding(EntityUid uid, MobGrenadeTarget target, EntityUid grenade, MobGrenadeRules rules,
        out EntityCoordinates at, float? fuse = null)
    {
        at = default;
        if (!_maps.TryFindGridAt(target.Position, out var grid, out var gridComp)
            || !TryComp<OnUseTimerTriggerComponent>(grenade, out var timer))
            return false;

        var fuseLeft = fuse ?? timer.Delay;
        var from = _xform.GetMapCoordinates(uid);
        var there = target.Position;
        var speed = ThrowSpeed(uid);
        Spared(uid, target.Uid, from, rules);

        var centre = _maps.TileIndicesFor(grid, gridComp, there);
        var reach = (int) MathF.Ceiling(rules.LandNear);
        var best = float.MaxValue;
        MapCoordinates? landing = null;
        for (var dx = -reach; dx <= reach; dx++)
        {
            for (var dy = -reach; dy <= reach; dy++)
            {
                var tile = centre + new Vector2i(dx, dy);
                var spot = _maps.GridTileToWorld(grid, gridComp, tile);
                var near = Vector2.Distance(spot.Position, there.Position);
                if (near > rules.LandNear || near >= best)
                    continue;

                var distance = Vector2.Distance(spot.Position, from.Position);
                if (distance > rules.ThrowRange || distance <= rules.BlastRadius
                    || fuseLeft - distance / speed < rules.MinFuse
                    || !_maps.TryGetTileRef(grid, gridComp, tile, out var tileRef) || tileRef.Tile.IsEmpty
                    || _turf.IsTileBlocked(tileRef, CollisionGroup.Impassable)
                    || !SparesEveryone(from.Position, spot.Position, rules.BlastRadius)
                    || !ClearThrow(uid, from, spot) || !Clear(uid, spot, there) || BreaksWindow(uid, from, spot))
                    continue;

                best = near;
                landing = spot;
            }
        }

        if (landing is not { } found)
            return false;

        at = _xform.ToCoordinates(grid, found);
        return true;
    }

    /// <summary>Whether a throw from here to there, or its blast, would break a window open to space.</summary>
    private bool BreaksWindow(EntityUid uid, MapCoordinates from, MapCoordinates to)
    {
        return _windowCare.Cares(uid) && _windowCare.VentingWindowNearThrow(uid, from, to);
    }

    /// <summary>Whether a thrown grenade flies clear between two points: nothing it would hit, loose crates included.</summary>
    private bool ClearThrow(EntityUid uid, MapCoordinates a, MapCoordinates b)
    {
        // Mobs are left to Spared: the hostile may be struck, and those the throw spares are checked there.
        return _interaction.InRangeUnobstructed(a, b, Vector2.Distance(a.Position, b.Position) + 0.01f,
            CollisionGroup.ThrownItem, blocker => blocker == uid || HasComp<MobStateComponent>(blocker));
    }

    /// <summary>Whether nothing built into the grid stands between two points, for the blast's reach.</summary>
    private bool Clear(EntityUid uid, MapCoordinates a, MapCoordinates b)
    {
        return _interaction.InRangeUnobstructed(a, b, Vector2.Distance(a.Position, b.Position) + 0.01f,
            CollisionGroup.Impassable, blocker => blocker == uid || !Transform(blocker).Anchored);
    }

    /// <summary>Collects where everyone stands that a throw from here must not hurt.</summary>
    private void Spared(EntityUid uid, EntityUid hostile, MapCoordinates from, MobGrenadeRules rules)
    {
        var spareDowned = CompOrNull<MobGrenadeComponent>(uid)?.SpareDowned;
        _spared.Clear();
        _mobsNear.Clear();
        _lookup.GetEntitiesInRange(from, rules.ThrowRange + rules.BlastRadius, _mobsNear);
        foreach (var mob in _mobsNear)
        {
            if (mob.Owner == uid || mob.Owner == hostile || _mobs.IsDead(mob.Owner, mob.Comp))
                continue;

            var ev = new MobGrenadeSpareEvent(mob.Owner);
            RaiseLocalEvent(uid, ref ev);
            var spare = (ev.Handled ? ev.Spare : !_senses.IsHostileTo(uid, mob.Owner))
                        && (spareDowned != false || !Downed(mob.Owner));
            if (spare)
                _spared.Add(_xform.GetWorldPosition(mob.Owner));
        }
    }

    /// <summary>Whether a mob is an NPC already down: dead, or past going down by numob's measure. A player's body never is.</summary>
    private bool Downed(EntityUid mob)
    {
        return !HasComp<ActorComponent>(mob) && _ai.IsDowned(mob);
    }

    /// <summary>Whether nobody in <see cref="_spared"/> is in the blast or in the grenade's way.</summary>
    private bool SparesEveryone(Vector2 from, Vector2 spot, float radius)
    {
        foreach (var position in _spared)
        {
            if (Vector2.Distance(position, spot) <= radius || DistanceToSegment(position, from, spot) < LineClearance)
                return false;
        }

        return true;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var length = ab.LengthSquared();
        if (length <= 0f)
            return Vector2.Distance(point, a);
        var t = Math.Clamp(Vector2.Dot(point - a, ab) / length, 0f, 1f);
        return Vector2.Distance(point, a + ab * t);
    }

    private float ThrowSpeed(EntityUid uid)
    {
        return CompOrNull<HandsComponent>(uid)?.BaseThrowspeed ?? 10f;
    }

    /// <summary>Whether the item is a grenade on a timer that hasn't been armed.</summary>
    private bool IsGrenade(EntityUid item)
    {
        return HasComp<OnUseTimerTriggerComponent>(item) && !HasComp<ActiveTimerTriggerComponent>(item);
    }

    /// <summary>A grenade the mob holds, or wears in a slot, that is not already armed. The slot is null for one in hand.</summary>
    private bool FindGrenade(EntityUid uid, [NotNullWhen(true)] out EntityUid? grenade, out string? slot)
    {
        grenade = null;
        slot = null;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!IsGrenade(held))
                continue;
            grenade = held;
            return true;
        }

        var slots = _inventory.GetSlotEnumerator(uid);
        while (slots.NextItem(out var item, out var definition))
        {
            if (!IsGrenade(item))
                continue;
            grenade = item;
            slot = definition.Name;
            return true;
        }

        return false;
    }

    /// <summary>Whether the mob holds the item or wears it in a slot, and in which slot.</summary>
    private bool Carries(EntityUid uid, EntityUid item, out string? slot)
    {
        slot = null;
        if (_hands.IsHolding(uid, item, out _))
            return true;

        if (Transform(item).ParentUid != uid || !_inventory.TryGetContainingSlot(item, out var definition))
            return false;

        slot = definition.Name;
        return true;
    }

    /// <summary>Whether it has a hand free for a grenade, or can free one by taking a two-handed item in one.</summary>
    private bool HasThrowingHand(EntityUid uid)
    {
        return _hands.TryGetEmptyHand(uid, out _) || WieldedItem(uid) != null;
    }

    private EntityUid? WieldedItem(EntityUid uid)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (TryComp<WieldableComponent>(held, out var wield) && wield.Wielded)
                return held;
        }

        return null;
    }

    /// <summary>
    /// Takes the grenade in hand, shouts, arms it and keeps the hunt off the hostile until it has gone off. A landing
    /// planned from somewhere else, as when it went to pick the grenade up, is planned again from where it stands.
    /// </summary>
    public bool Ready(EntityUid uid, EntityUid grenade, EntityUid target, EntityCoordinates at, MobGrenadeRules rules,
        MapCoordinates? targetPosition = null)
    {
        if (!TryComp<OnUseTimerTriggerComponent>(grenade, out var timer) || !IsGrenade(grenade)
            || Transform(uid).GridUid == null || !Carries(uid, grenade, out var slot)
            || TerminatingOrDeleted(target) || !MayThrow(uid, out var attempt, out var group))
            return false;

        // A mob of the same group who planned in the same moment may have thrown first.
        var now = _timing.CurTime;
        if (OnCooldown(group, now))
            return false;

        var aimed = new MobGrenadeTarget(target, targetPosition ?? _xform.GetMapCoordinates(target));
        var from = _xform.GetMapCoordinates(uid);
        var landing = _xform.ToMapCoordinates(at);
        var distance = Vector2.Distance(from.Position, landing.Position);
        if (landing.MapId != from.MapId || distance > rules.ThrowRange || distance <= rules.BlastRadius)
        {
            if (!TryFindLanding(uid, aimed, grenade, rules, out at))
                return false;
            landing = _xform.ToMapCoordinates(at);
            distance = Vector2.Distance(from.Position, landing.Position);
        }

        var active = _hands.GetActiveItem(uid);
        var wielded = WieldedItem(uid);
        if (wielded != null && !_hands.IsHolding(uid, grenade, out _))
            _mobInventory.Unwield(uid, wielded.Value);
        if (!TakeInHand(uid, grenade, slot))
        {
            Regrip(uid, active, wielded != null);
            return false;
        }

        var flight = distance / ThrowSpeed(uid);
        var cook = Math.Clamp(attempt.CookTime, 0f, MathF.Max(0f, timer.Delay - rules.MinFuse - flight));

        Shout(uid, grenade);
        _trigger.StartTimer((grenade, timer), uid);
        var armed = EnsureComp<MobArmedGrenadeComponent>(uid);
        armed.Grenade = grenade;
        armed.At = at;
        armed.Target = target;
        armed.TargetPosition = _ai.Anchor(aimed.Position);
        armed.Rules = rules;
        armed.ThrowTime = now + TimeSpan.FromSeconds(cook);
        armed.Regrip = active == grenade ? null : active;
        armed.Rewield = wielded != null;
        _cooldowns[group] = now + TimeSpan.FromSeconds(rules.GroupCooldown);
        var hold = now + TimeSpan.FromSeconds(timer.Delay + 0.5f);
        if (!_blastHolds.TryGetValue(target, out var held) || held < hold)
            _blastHolds[target] = hold;
        return true;
    }

    /// <summary>Takes the item it had ready back in its active hand, and in both if it was wielded.</summary>
    private void Regrip(EntityUid uid, EntityUid? item, bool wield)
    {
        if (item is not { } gun || !_hands.IsHolding(uid, gun, out _))
            return;

        _hands.TrySelect(uid, gun);
        if (wield && TryComp<WieldableComponent>(gun, out var wieldable) && !wieldable.Wielded)
            _wieldable.TryWield(gun, wieldable, uid);
    }

    /// <summary>Into a free hand: straight out of its slot, or unequipped first, as a weapon is drawn.</summary>
    private bool TakeInHand(EntityUid uid, EntityUid item, string? slot)
    {
        if (_hands.IsHolding(uid, item, out _))
            return _hands.TrySelect(uid, item);

        return _mobInventory.TakeFromSlot(uid, item, slot);
    }

    /// <summary>
    /// Shouts a grenade warning: the mob's own grenade bark, or a plain line when it has none or the bark is resting.
    /// It is a fair warning, so a resting bark never keeps it quiet.
    /// </summary>
    private void Shout(EntityUid uid, EntityUid grenade)
    {
        if (_bark.TryBark(uid, MobBarkKind.Grenade))
            return;

        var lines = HasComp<ExplodeOnTriggerComponent>(grenade) ? FragLines : OtherLines;
        _chat.TrySendInGameICMessage(uid, Loc.GetString(_random.Pick(lines)), InGameICChatType.Speak,
            hideChat: false, checkRadioPrefix: false);
    }

    /// <summary>Throws the held grenade once its cook time is up. True when there is nothing left to throw.</summary>
    public bool Tick(EntityUid uid)
    {
        if (!TryComp<MobArmedGrenadeComponent>(uid, out var armed))
            return true;
        if (_timing.CurTime < armed.ThrowTime)
            return false;

        return TryThrowSafely((uid, armed));
    }

    /// <summary>
    /// Gets an armed grenade out of the mob's hand as its task ends: thrown if it is safe to, else left to
    /// <see cref="Update"/> while the fuse allows; dropped if it can no longer throw.
    /// </summary>
    public void Release(EntityUid uid)
    {
        if (!TryComp<MobArmedGrenadeComponent>(uid, out var armed))
            return;

        if (_mobs.IsAlive(uid) && _npcCombat.CanNpcShoot(uid))
            TryThrowSafely((uid, armed));
        else
            Drop((uid, armed));
    }

    /// <summary>
    /// Throws where it was aimed if that still spares everyone, or to a new spot that does. With no safe spot it
    /// keeps hold while the fuse allows, then throws as aimed: a blast in its hand is worse. True once thrown.
    /// </summary>
    private bool TryThrowSafely(Entity<MobArmedGrenadeComponent> ent)
    {
        var (uid, armed) = ent;
        if (!TryComp<ActiveTimerTriggerComponent>(armed.Grenade, out var timer))
        {
            Throw(ent);
            return true;
        }

        var from = _xform.GetMapCoordinates(uid);
        var aimed = _xform.ToMapCoordinates(armed.At);
        var rules = armed.Rules;
        Spared(uid, armed.Target, from, rules);
        if (Vector2.Distance(from.Position, aimed.Position) > rules.BlastRadius
            && ClearThrow(uid, from, aimed)
            && !BreaksWindow(uid, from, aimed)
            && SparesEveryone(from.Position, aimed.Position, rules.BlastRadius))
        {
            Throw(ent);
            return true;
        }

        var target = new MobGrenadeTarget(armed.Target, _ai.ToMap(armed.TargetPosition));
        if (TryFindLanding(uid, target, armed.Grenade, rules, out var landing, timer.TimeRemaining))
        {
            armed.At = landing;
            Throw(ent);
            return true;
        }

        var flight = Vector2.Distance(from.Position, aimed.Position) / ThrowSpeed(uid);
        // Wait a tick for the way to clear, while a later throw still lands with its least fuse.
        if (timer.TimeRemaining - flight - (float) _timing.TickPeriod.TotalSeconds > rules.MinFuse)
            return false;

        Throw(ent);
        return true;
    }

    private void Throw(Entity<MobArmedGrenadeComponent> ent)
    {
        var grenade = ent.Comp.Grenade;
        if (!TerminatingOrDeleted(grenade) && _hands.IsHolding(ent.Owner, grenade, out _)
            && _hands.TryDrop(ent.Owner, grenade, checkActionBlocker: false))
        {
            var direction = _xform.ToMapCoordinates(ent.Comp.At).Position - _xform.GetWorldPosition(ent.Owner);
            if (direction.LengthSquared() > 0.01f)
                _throwing.TryThrow(grenade, direction, ThrowSpeed(ent.Owner), ent.Owner, compensateFriction: true);
        }

        Finish(ent);
    }

    private void Drop(Entity<MobArmedGrenadeComponent> ent)
    {
        if (!TerminatingOrDeleted(ent.Comp.Grenade) && _hands.IsHolding(ent.Owner, ent.Comp.Grenade, out _))
            _hands.TryDrop(ent.Owner, ent.Comp.Grenade, checkActionBlocker: false);

        Finish(ent);
    }

    private void Finish(Entity<MobArmedGrenadeComponent> ent)
    {
        var (regrip, rewield) = (ent.Comp.Regrip, ent.Comp.Rewield);
        RemComp<MobArmedGrenadeComponent>(ent);
        Regrip(ent, regrip, rewield);
    }

    /// <summary>
    /// Safety net: a mob that goes down or stops thinking with an armed grenade in hand drops it, and one whose throw
    /// time passed without its task throwing it throws it.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobArmedGrenadeComponent>();
        while (query.MoveNext(out var uid, out var armed))
        {
            if (TerminatingOrDeleted(armed.Grenade) || !_hands.IsHolding(uid, armed.Grenade, out _))
                Finish((uid, armed));
            else if (!_mobs.IsAlive(uid) || !_npcCombat.CanNpcShoot(uid))
                Drop((uid, armed));
            else if (now >= armed.ThrowTime + ThrowGrace)
                TryThrowSafely((uid, armed));
        }

        Prune(_nextTry, now);
        Prune(_blastHolds, now);
    }

    private void Prune(Dictionary<EntityUid, TimeSpan> table, TimeSpan now)
    {
        foreach (var (uid, until) in table)
        {
            if (now >= until || TerminatingOrDeleted(uid))
                table.Remove(uid);
        }
    }
}
