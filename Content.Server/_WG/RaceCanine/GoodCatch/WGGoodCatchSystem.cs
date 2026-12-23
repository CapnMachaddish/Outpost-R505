using Content.Server._NF.CryoSleep;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Damage.Components;
using Content.Shared._WG.RaceCanine.Mouth;
using Content.Shared._WG.TennisBall;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Temperature;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceCanine.GoodCatch;

/// <summary>
/// Catching with the teeth: a key pressed just before a thrown thing arrives, a verb to pick one up, and the same key
/// to drop it. A chew toy goes in the mask slot, where it can be seen and chewed; anything else in a slot of its own.
/// </summary>
public sealed partial class WGGoodCatchSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrownItemSystem _thrown = default!;
    [Dependency] private WGCanineMouthSystem _mouth = default!;

    private const string MaskSlot = "mask";

    /// <summary>How close a Canine has to be for a throw to become a game of fetch, in tiles.</summary>
    private const float FetchRange = 20f;

    private static readonly TimeSpan FetchTime = TimeSpan.FromMinutes(3);

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    /// <summary>Things caught this tick, whose flight ends once the collision that brought them is over.</summary>
    private readonly List<EntityUid> _caught = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ThrownEvent>(OnThrown);
        SubscribeLocalEvent<WGGoodCatchComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGGoodCatchComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGGoodCatchComponent, WGGoodCatchActionEvent>(OnAction);
        SubscribeLocalEvent<WGGoodCatchComponent, ThrowHitByEvent>(OnHitBy);
        SubscribeLocalEvent<WGGoodCatchComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGGoodCatchComponent, WGMouthLetGoAlertEvent>(OnLetGo);
        SubscribeLocalEvent<WGGoodCatchComponent, GetVerbsEvent<Verb>>(OnGetTakeVerb);
        SubscribeLocalEvent<WGGoodCatchComponent, WGTakeFromMouthDoAfterEvent>(OnTakenOut);
        SubscribeLocalEvent<WGGoodCatchComponent, DisarmedEvent>(OnDisarmed);
        SubscribeLocalEvent<WGGoodCatchComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<WGGoodCatchComponent, EntGotInsertedIntoContainerMessage>(OnPutAway);
        SubscribeLocalEvent<WGGoodCatchComponent, CryosleepBeforeMindRemovedEvent>(OnCryo);
        SubscribeLocalEvent<WGGoodCatchComponent, BeforeGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<WGGoodCatchComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WGGoodCatchComponent, CuffedStateChangeEvent>(OnCuffed);
        SubscribeLocalEvent<WGGoodCatchComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGGoodCatchComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGGoodCatchComponent, ExaminedEvent>(OnExamined);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_caught.Count == 0)
            return;

        foreach (var item in _caught)
        {
            if (TryComp<ThrownItemComponent>(item, out var thrown))
                _thrown.StopThrow(item, thrown);
        }

        _caught.Clear();
    }

    private void OnMapInit(Entity<WGGoodCatchComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Mouth = _containers.EnsureContainer<ContainerSlot>(ent, WGGoodCatchComponent.ContainerId);
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGGoodCatchComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        TryDrop(ent);
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    /// <summary>What is between the teeth: something carried, or a chew toy.</summary>
    public EntityUid? Held(Entity<WGGoodCatchComponent> ent)
    {
        if (Carried(ent) is { } carried)
            return carried;

        return _inventory.TryGetSlotEntity(ent, MaskSlot, out var worn) && HasComp<WGChewToyComponent>(worn) ? worn : null;
    }

    /// <summary>What is in the mouth and not worn, so that nothing else would look after it.</summary>
    private static EntityUid? Carried(Entity<WGGoodCatchComponent> ent)
    {
        return ent.Comp.Mouth?.ContainedEntity;
    }

    #region Catching

    private void OnAction(Entity<WGGoodCatchComponent> ent, ref WGGoodCatchActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = Held(ent) != null ? TryDrop(ent) : TrySnap(ent);
    }

    /// <summary>Gets ready to catch the next thing that hits this Canine.</summary>
    public bool TrySnap(Entity<WGGoodCatchComponent> ent)
    {
        if (!_mouth.CanBite(ent))
            return false;

        ent.Comp.SnapUntil = _timing.CurTime + ent.Comp.Window;
        return true;
    }

    /// <summary>A thrown thing only hits the one it was thrown at, or whoever got in its way.</summary>
    private void OnHitBy(Entity<WGGoodCatchComponent> ent, ref ThrowHitByEvent args)
    {
        if (_timing.CurTime > ent.Comp.SnapUntil || args.User == ent.Owner || !_mouth.CanBite(ent, popup: false))
            return;

        ent.Comp.SnapUntil = TimeSpan.Zero;
        if (!CanHold(ent, args.Thrown))
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-catch-refuse", ("item", args.Thrown)), ent, ent);
            return;
        }

        if (!Take(ent, args.Thrown))
            return;

        _caught.Add(args.Thrown);
        _audio.PlayPvs(ent.Comp.CatchSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-canine-catch-caught", ("user", Identity.Entity(ent, EntityManager)), ("item", args.Thrown)), ent);
    }

    /// <summary>Whether this mouth takes a thing: small, with nothing harmful about it or inside it.</summary>
    public bool CanHold(Entity<WGGoodCatchComponent> ent, EntityUid item)
    {
        return HasComp<ItemComponent>(item) && _whitelist.IsWhitelistPass(ent.Comp.Whitelist, item) && IsHarmless(ent, item);
    }

    /// <summary>Blunt, cold, not armed, no medicine and nobody. What is inside a thing counts too.</summary>
    private bool IsHarmless(Entity<WGGoodCatchComponent> ent, EntityUid item)
    {
        // Anything that could hold a mind is left out, played or not, so that nobody learns which it is.
        if (_whitelist.IsBlacklistPass(ent.Comp.Blacklist, item) || HasComp<MobStateComponent>(item) || HasComp<MindContainerComponent>(item))
            return false;

        if (TryComp<MeleeWeaponComponent>(item, out var melee) && melee.Damage.GetTotal() > ent.Comp.MaxDamage
            || TryComp<DamageOtherOnHitComponent>(item, out var thrown) && thrown.Damage is { } harm && harm.GetTotal() > ent.Comp.MaxDamage
            || TryComp<ItemToggleComponent>(item, out var toggle) && toggle.Activated)
            return false;

        var hot = new IsHotEvent();
        RaiseLocalEvent(item, hot);
        if (hot.IsHot)
            return false;

        var children = Transform(item).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!IsHarmless(ent, child))
                return false;
        }

        return true;
    }

    #endregion

    #region Carrying

    private void OnGetVerbs(Entity<WGGoodCatchComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var item = args.Target;
        if (!args.CanInteract || !args.CanAccess || Held(ent) != null || !CanHold(ent, item))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryPickUp(ent, item),
            Text = Loc.GetString("wg-canine-catch-verb"),
            Message = Loc.GetString("wg-canine-catch-verb-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Takes a thing in reach between the teeth.</summary>
    public bool TryPickUp(Entity<WGGoodCatchComponent> ent, EntityUid item)
    {
        if (!_mouth.CanBite(ent) || !CanHold(ent, item))
            return false;

        if (Transform(item).Anchored || !_blocker.CanPickup(ent, item) || !Take(ent, item))
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-catch-stuck", ("item", item)), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-canine-catch-taken", ("user", Identity.Entity(ent, EntityManager)), ("item", item)), ent);
        return true;
    }

    private bool Take(Entity<WGGoodCatchComponent> ent, EntityUid item)
    {
        if (HasComp<WGChewToyComponent>(item))
            return _inventory.TryEquip(ent, item, MaskSlot, silent: true);

        return ent.Comp.Mouth is { } mouth && _containers.Insert(item, mouth);
    }

    /// <summary>Drops what is held. Close to whoever threw it, that brings it back, and they are told so.</summary>
    public bool TryDrop(Entity<WGGoodCatchComponent> ent)
    {
        if (Held(ent) is not { } item)
            return false;

        var dropped = Carried(ent) == item
            ? DropCarried(ent)
            : _inventory.TryUnequip(ent, MaskSlot, silent: true, force: true);
        if (!dropped)
            return false;

        if (!TryComp<WGFetchComponent>(item, out var fetch) || _timing.CurTime > fetch.Until || TerminatingOrDeleted(fetch.Thrower)
            || fetch.Thrower == ent.Owner || !_transform.InRange(ent.Owner, fetch.Thrower, ent.Comp.ReturnRange))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-canine-catch-returned", ("user", Identity.Entity(ent, EntityManager)), ("item", item)),
            ent, fetch.Thrower, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-canine-catch-returned-self",
            ("item", item), ("target", Identity.Entity(fetch.Thrower, EntityManager))), ent, ent);
        RemComp<WGFetchComponent>(item);
        return true;
    }

    private void OnLetGo(Entity<WGGoodCatchComponent> ent, ref WGMouthLetGoAlertEvent args)
    {
        if (!args.Handled)
            args.Handled = TryDrop(ent);
    }

    private void OnDowned(Entity<WGGoodCatchComponent> ent, ref DownedEvent args)
    {
        TryDrop(ent);
    }

    private void OnCuffed(Entity<WGGoodCatchComponent> ent, ref CuffedStateChangeEvent args)
    {
        if (TryComp<CuffableComponent>(ent, out var cuffs) && !cuffs.CanStillInteract)
            TryDrop(ent);
    }

    private void OnInserted(Entity<WGGoodCatchComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == WGGoodCatchComponent.ContainerId)
            EnsureComp<WGMouthFullComponent>(ent);
    }

    private void OnRemoved(Entity<WGGoodCatchComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == WGGoodCatchComponent.ContainerId && !TerminatingOrDeleted(ent))
            RemComp<WGMouthFullComponent>(ent);
    }

    /// <summary>Nothing is carried in secret.</summary>
    private void OnExamined(Entity<WGGoodCatchComponent> ent, ref ExaminedEvent args)
    {
        if (Carried(ent) is { } item)
            args.PushMarkup(Loc.GetString("wg-canine-catch-examine", ("user", Identity.Entity(ent, EntityManager)), ("item", item)));
    }

    #endregion

    #region Letting others have it

    private void OnGetTakeVerb(Entity<WGGoodCatchComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !args.CanComplexInteract || args.Hands == null || args.User == ent.Owner
            || Carried(ent) is not { } item)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Act = () => StartTakingOut(ent, user, item),
            Text = Loc.GetString("wg-canine-catch-verb-out", ("item", item)),
            Icon = VerbIcon,
        });
    }

    /// <summary>Has someone work a thing out of this mouth.</summary>
    public bool StartTakingOut(Entity<WGGoodCatchComponent> ent, EntityUid user, EntityUid item)
    {
        if (Carried(ent) != item || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.TakeDelay,
                new WGTakeFromMouthDoAfterEvent(), ent, ent, item)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-canine-catch-out-start", ("user", Identity.Entity(user, EntityManager)), ("item", item)),
            ent, ent, PopupType.Medium);
        return true;
    }

    private void OnTakenOut(Entity<WGGoodCatchComponent> ent, ref WGTakeFromMouthDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || Carried(ent) is not { } item || item != args.Used || !DropCarried(ent))
            return;

        args.Handled = true;
        _hands.PickupOrDrop(args.User, item);
        _adminLog.Add(LogType.Stripping, LogImpact.Low,
            $"{ToPrettyString(args.User):actor} took {ToPrettyString(item):item} out of the mouth of {ToPrettyString(ent.Owner):target}");
    }

    private void OnDisarmed(Entity<WGGoodCatchComponent> ent, ref DisarmedEvent args)
    {
        TryDrop(ent);
    }

    #endregion

    #region Never lost with the body

    /// <summary>Drops what is carried, here or somewhere else. What is worn follows the rules for clothes.</summary>
    private bool DropCarried(Entity<WGGoodCatchComponent> ent, EntityUid? beside = null)
    {
        return ent.Comp.Mouth is { ContainedEntity: { } item } mouth
               && _containers.Remove(item, mouth, force: true, destination: _transform.GetMoverCoordinates(beside ?? ent.Owner));
    }

    /// <summary>A locker, a cryopod, a mech or anything else the Canine is put into.</summary>
    private void OnPutAway(Entity<WGGoodCatchComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        DropCarried(ent, args.Container.Owner);
    }

    private void OnCryo(Entity<WGGoodCatchComponent> ent, ref CryosleepBeforeMindRemovedEvent args)
    {
        DropCarried(ent, args.Cryopod);
    }

    private void OnGibbed(Entity<WGGoodCatchComponent> ent, ref BeforeGibbedEvent args)
    {
        DropCarried(ent);
    }

    /// <summary>The old body is off the map by now, so the thing goes to where the new one stands.</summary>
    private void OnPolymorphed(Entity<WGGoodCatchComponent> ent, ref PolymorphedEvent args)
    {
        DropCarried(ent, args.NewEntity);
    }

    #endregion

    /// <summary>Remembers who threw a small thing, if a Canine who could bring it back is around.</summary>
    private void OnThrown(ref ThrownEvent args)
    {
        if (args.User is not { } thrower || !HasComp<ItemComponent>(args.Thrown))
            return;

        var canines = EntityQueryEnumerator<WGGoodCatchComponent>();
        while (canines.MoveNext(out var uid, out var comp))
        {
            if (uid == thrower || !_transform.InRange(uid, thrower, FetchRange) || !CanHold((uid, comp), args.Thrown))
                continue;

            var fetch = EnsureComp<WGFetchComponent>(args.Thrown);
            fetch.Thrower = thrower;
            fetch.Until = _timing.CurTime + FetchTime;
            return;
        }
    }
}
