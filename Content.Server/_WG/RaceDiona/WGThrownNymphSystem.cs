using System.Linq;
using System.Numerics;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Nutrition.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Alert;
using Content.Shared.Armor;
using Content.Shared.Atmos.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// A Diona plucks a nymph off itself, tells it to fetch or to cling, and it is thrown. In the hand it is an item with the
/// whole animal inside, so anyone can catch it, pet it, bag it or keep it, and wherever it touches the ground it gets out.
/// </summary>
public sealed partial class WGThrownNymphSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGBuriedCacheSystem _caches = default!;
    [Dependency] private WGCrowdSystem _crowd = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGSentNymphSystem _sent = default!;

    private static readonly ProtoId<AlertPrototype> LegAlert = "WGNymphOnLeg";

    private static readonly EntProtoId HeldNymph = "WGHeldNymph";

    private static readonly SoundSpecifier Chirp = new SoundPathSpecifier("/Audio/Animals/nymph_chirp.ogg");

    private static readonly WGNymphPart[] Parts = [WGNymphPart.Stomach, WGNymphPart.Lungs];

    /// <summary>How near a nymph has to come to climb in, in tiles.</summary>
    private const float HomeRange = 1.6f;

    /// <summary>A thrown thing slides on after it lands. Below this speed, or after this time, it lies still.</summary>
    private const float StillSpeed = 0.7f;
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(0.5);

    /// <summary>How near a person's edge a nymph has to come to rest to have been thrown at them, in tiles.</summary>
    private const float FeetRange = 0.3f;

    /// <summary>Damage above which a thing that can be swung is a weapon. A bare fist does 5.</summary>
    private const float WeaponDamage = 5f;

    private static readonly TimeSpan PetWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ChirpWait = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan PullOffTime = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.25);
    private TimeSpan _nextCheck;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNymphThrowerComponent, GetVerbsEvent<Verb>>(OnThrowerVerbs);
        SubscribeLocalEvent<WGNymphThrowerComponent, WGPluckNymphDoAfterEvent>(OnPlucked);
        SubscribeLocalEvent<WGNymphThrowerComponent, BeforeThrowEvent>(OnBeforeThrow);
        SubscribeLocalEvent<WGNymphThrowerComponent, RejuvenateEvent>(OnThrowerRejuvenate);

        SubscribeLocalEvent<WGHeldNymphComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<WGHeldNymphComponent, GetVerbsEvent<Verb>>(OnHeldVerbs);
        SubscribeLocalEvent<WGHeldNymphComponent, ExaminedEvent>(OnHeldExamined);
        SubscribeLocalEvent<WGHeldNymphComponent, ThrownEvent>(OnThrown);
        SubscribeLocalEvent<WGHeldNymphComponent, ThrowDoHitEvent>(OnHit);

        SubscribeLocalEvent<WGNymphErrandComponent, GetVerbsEvent<InteractionVerb>>(OnErrandVerbs);
        SubscribeLocalEvent<WGNymphErrandComponent, MobStateChangedEvent>(OnErrandMobState);
        SubscribeLocalEvent<WGNymphErrandComponent, EntityTerminatingEvent>(OnErrandGone);
        SubscribeLocalEvent<WGNymphLoadComponent, EntRemovedFromContainerMessage>(OnUnloaded);

        SubscribeLocalEvent<WGClungToComponent, GetVerbsEvent<InteractionVerb>>(OnLegVerbs);
        SubscribeLocalEvent<WGClungToComponent, WGPullOffNymphAlertEvent>(OnLegAlert);
        SubscribeLocalEvent<WGClungToComponent, WGPullOffNymphDoAfterEvent>(OnPulledOff);
        SubscribeLocalEvent<WGClungToComponent, ExaminedEvent>(OnLegExamined);
        SubscribeLocalEvent<WGClungToComponent, BeforeGibbedEvent>(OnLegGibbed);
        SubscribeLocalEvent<WGClungToComponent, EntityTerminatingEvent>(OnLegGone);
        SubscribeLocalEvent<WGClingWaitComponent, RejuvenateEvent>(OnWaitRejuvenate);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var held = EntityQueryEnumerator<WGHeldNymphComponent>();
        while (held.MoveNext(out var uid, out var comp))
        {
            if (!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid))
                Follow((uid, comp), now);
        }

        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        var errands = EntityQueryEnumerator<WGNymphErrandComponent>();
        while (errands.MoveNext(out var uid, out var errand))
        {
            RunErrand((uid, errand), now);
        }

        // Paused ones too: someone put away in cryosleep gives it back.
        var legs = AllEntityQuery<WGClungToComponent>();
        while (legs.MoveNext(out var uid, out var leg))
        {
            if (now >= leg.Until || Paused(uid) || !_mobState.IsAlive(uid) || _containers.IsEntityInContainer(uid)
                || TerminatingOrDeleted(leg.Nymph) || !_mobState.IsAlive(leg.Nymph) || !IsPartOf(leg.Nymph, leg.Diona)
                || TryComp<FlammableComponent>(uid, out var fire) && fire.OnFire)
            {
                LetGo((uid, leg), null);
                continue;
            }

            if (now < leg.NextChirp)
                continue;

            leg.NextChirp = now + ChirpWait;
            _audio.PlayPvs(Chirp, uid);
        }
    }

    #region Plucking

    private void OnThrowerVerbs(Entity<WGNymphThrowerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract)
            return;

        if (OutOf(ent) is { } nymph)
        {
            if (IsOnLoan(ent))
                return;

            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-diona-throw-verb-forget"),
                Message = Loc.GetString("wg-diona-throw-verb-forget-message"),
                ConfirmationPopup = true,
                Act = () => Forget(ent, nymph),
            });
            return;
        }

        var category = new VerbCategory("wg-diona-throw-verbs", null);
        if (TryComp<WGNymphSenderComponent>(ent, out var sender))
        {
            foreach (var part in Parts)
            {
                if (!_sent.CanLetOut((ent, sender), part))
                    continue;

                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString($"wg-diona-nymph-part-{part.ToString().ToLowerInvariant()}.menu"),
                    Message = Loc.GetString($"wg-diona-throw-message-{part.ToString().ToLowerInvariant()}"),
                    Category = category,
                    Act = () => TryPluck(ent, part),
                });
            }
        }

        if (!TryComp<WGCrowdComponent>(ent, out var crowd) || crowd.Extras.Count == 0)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-throw-verb-extra"),
            Message = Loc.GetString("wg-diona-throw-message-extra"),
            Category = category,
            Act = () => TryPluck(ent, null),
        });
    }

    /// <summary>The nymph of a Diona that is out and about, whether it was plucked or sent.</summary>
    private EntityUid? OutOf(Entity<WGNymphThrowerComponent> ent)
    {
        if (CompOrNull<WGNymphSenderComponent>(ent)?.Out is { } sent)
            return sent;

        return ent.Comp.Plucked is { } plucked && !TerminatingOrDeleted(plucked) && !_mobState.IsDead(plucked) ? plucked : null;
    }

    /// <summary>Starts plucking a part, or an extra nymph if no part is named.</summary>
    public bool TryPluck(Entity<WGNymphThrowerComponent> ent, WGNymphPart? part)
    {
        if (!_body.CanAct(ent) || !CanPluck(ent, part))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.PluckTime, new WGPluckNymphDoAfterEvent(part), ent)
        {
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        });
    }

    private bool CanPluck(Entity<WGNymphThrowerComponent> ent, WGNymphPart? part)
    {
        var there = part is { } own
            ? TryComp<WGNymphSenderComponent>(ent, out var sender) && _sent.CanLetOut((ent, sender), own)
            : TryComp<WGCrowdComponent>(ent, out var crowd) && crowd.Extras.Count > 0;

        if (OutOf(ent) == null && there && _hands.TryGetEmptyHand(ent, out _))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-diona-throw-refuse-pluck"), ent, ent);
        return false;
    }

    private void OnPlucked(Entity<WGNymphThrowerComponent> ent, ref WGPluckNymphDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_body.CanAct(ent) || !CanPluck(ent, args.Part))
            return;

        EntityUid nymph;
        if (args.Part is { } part)
            nymph = _sent.LetOut((ent, Comp<WGNymphSenderComponent>(ent)), part);
        else if (!_crowd.TryLetGo((ent, Comp<WGCrowdComponent>(ent)), out nymph))
            return;

        ent.Comp.Plucked = nymph;
        Wrap(nymph, ent, WGNymphOrder.Fetch, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-plucked", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-hint"), ent, ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} plucked {ToPrettyString(nymph):entity}");
    }

    /// <summary>Whether someone has the body for a time only. Its nymphs aren't theirs to give up.</summary>
    private bool IsOnLoan(EntityUid diona)
    {
        return HasComp<WGBorrowedBodyComponent>(diona) && CompOrNull<WGCouncilComponent>(diona)?.LenderSeat != null;
    }

    /// <summary>The Diona gives up on a nymph it can't get back. It dies, wherever it is, with what that costs.</summary>
    private void Forget(Entity<WGNymphThrowerComponent> ent, EntityUid nymph)
    {
        if (OutOf(ent) != nymph || IsOnLoan(ent) || !_body.CanAct(ent))
            return;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} gave up {ToPrettyString(nymph):entity}");
        _popup.PopupCoordinates(Loc.GetString("wg-diona-throw-withered"), Transform(nymph).Coordinates, PopupType.Medium);
        _sent.DropCarried(nymph);
        _body.DropGear(nymph);
        QueueDel(nymph);
    }

    private void OnThrowerRejuvenate(Entity<WGNymphThrowerComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.NextTrick = TimeSpan.Zero;
    }

    #endregion

    #region In the hand

    /// <summary>Puts a nymph into someone's hand as an item. Without a free hand it is on the floor, and gets out at once.</summary>
    private void Wrap(EntityUid nymph, EntityUid diona, WGNymphOrder order, EntityUid holder)
    {
        EndErrand(nymph);
        var item = SpawnAtPosition(HeldNymph, _transform.GetMoverCoordinates(holder));
        var held = Comp<WGHeldNymphComponent>(item);
        held.Nymph = nymph;
        held.Diona = diona;
        held.Order = order;
        _body.Colour(item, nymph);
        if (!_containers.Insert(nymph, _containers.EnsureContainer<ContainerSlot>(item, WGHeldNymphComponent.Container)))
        {
            Del(item);
            return;
        }

        _hands.TryPickupAnyHand(holder, item);
    }

    /// <summary>Lets the animal out of the item, and does away with the item.</summary>
    private bool Unwrap(Entity<WGHeldNymphComponent> ent, EntityCoordinates where)
    {
        var nymph = ent.Comp.Nymph;
        if (!_containers.TryGetContainer(ent, WGHeldNymphComponent.Container, out var inside) || !inside.Contains(nymph)
            || !_containers.Remove(nymph, inside, destination: where))
            return false;

        QueueDel(ent);
        return true;
    }

    private void OnUseInHand(Entity<WGHeldNymphComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (args.User == ent.Comp.Diona)
            Tell(ent);
        else
            Pet(ent, args.User);
    }

    /// <summary>The Diona changes what the nymph is to do.</summary>
    private void Tell(Entity<WGHeldNymphComponent> ent)
    {
        SetOrder(ent, ent.Comp.Order == WGNymphOrder.Fetch ? WGNymphOrder.Cling : WGNymphOrder.Fetch);
        _popup.PopupEntity(Loc.GetString($"wg-diona-throw-order-{ent.Comp.Order.ToString().ToLowerInvariant()}"), ent.Comp.Diona, ent.Comp.Diona);
    }

    /// <summary>Tells a nymph in the hand what to do where it lands.</summary>
    public void SetOrder(Entity<WGHeldNymphComponent> ent, WGNymphOrder order)
    {
        ent.Comp.Order = order;
    }

    private void Pet(Entity<WGHeldNymphComponent> ent, EntityUid user)
    {
        if (_timing.CurTime < ent.Comp.NextPet)
            return;

        ent.Comp.NextPet = _timing.CurTime + PetWait;
        _audio.PlayPvs(Chirp, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-pet", ("user", Identity.Entity(user, EntityManager))), user);
    }

    private void OnHeldVerbs(Entity<WGHeldNymphComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (user != ent.Comp.Diona)
        {
            args.Verbs.Add(new Verb { Text = Loc.GetString("wg-diona-throw-verb-pet"), Act = () => Pet(ent, user) });
            return;
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(ent.Comp.Order == WGNymphOrder.Fetch ? "wg-diona-throw-verb-cling" : "wg-diona-throw-verb-fetch"),
            Act = () => Tell(ent),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-nymph-verb-take"),
            Act = () =>
            {
                var nymph = ent.Comp.Nymph;
                if (Unwrap(ent, _transform.GetMoverCoordinates(user)) && !Absorb(user, nymph))
                    GoHome(nymph, user, ent.Comp.Order);
            },
        });
    }

    private void OnHeldExamined(Entity<WGHeldNymphComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString($"wg-diona-throw-examine-{ent.Comp.Order.ToString().ToLowerInvariant()}"));
    }

    #endregion

    #region In the air

    /// <summary>Its Diona knows how far it can go. Anyone else can throw it too far.</summary>
    private void OnBeforeThrow(Entity<WGNymphThrowerComponent> ent, ref BeforeThrowEvent args)
    {
        if (HasComp<WGHeldNymphComponent>(args.ItemUid) && args.Direction.Length() > ent.Comp.Range)
            args.Direction = args.Direction.Normalized() * ent.Comp.Range;
    }

    private void OnThrown(Entity<WGHeldNymphComponent> ent, ref ThrownEvent args)
    {
        ent.Comp.Thrown = true;
        ent.Comp.Thrower = args.User;
        ent.Comp.From = _transform.GetMoverCoordinates(ent);
        ent.Comp.Hit = null;
        ent.Comp.SettledBy = null;
    }

    private void OnHit(Entity<WGHeldNymphComponent> ent, ref ThrowDoHitEvent args)
    {
        // What follows moves things about, which can't be done in the middle of a collision.
        if (ent.Comp.Thrown && IsPerson(args.Target))
            ent.Comp.Hit ??= args.Target;
    }

    /// <summary>
    /// Whether a nymph is still a part of that Diona. Once the body has come apart it is one of the three left of it, and
    /// has to be out on the floor for its player to be whole again.
    /// </summary>
    private bool IsPartOf(EntityUid nymph, EntityUid diona)
    {
        return !TerminatingOrDeleted(diona) && HasComp<WGNymphThrowerComponent>(diona)
               && (!HasComp<WGSentNymphComponent>(nymph) || CompOrNull<WGNymphSenderComponent>(diona)?.Out == nymph);
    }

    /// <summary>Watches a nymph that is an item: it gets out where it comes to rest, and not before.</summary>
    private void Follow(Entity<WGHeldNymphComponent> ent, TimeSpan now)
    {
        // An admin's empty one stays what it is.
        if (!ent.Comp.Nymph.IsValid())
            return;

        if (TerminatingOrDeleted(ent.Comp.Nymph) || !_containers.TryGetContainer(ent, WGHeldNymphComponent.Container, out var inside)
            || !inside.Contains(ent.Comp.Nymph))
        {
            QueueDel(ent);
            return;
        }

        if (!IsPartOf(ent.Comp.Nymph, ent.Comp.Diona))
        {
            // Out of the hand, the bag or the locker, whoever has it.
            var nymph = ent.Comp.Nymph;
            if (!Unwrap(ent, _transform.GetMoverCoordinates(ent)))
                return;

            _popup.PopupEntity(Loc.GetString("wg-diona-throw-free"), nymph, PopupType.Medium);
            _crowd.SendHome(nymph);
            return;
        }

        if (_containers.IsEntityInContainer(ent))
        {
            // Caught, or put away.
            ent.Comp.Thrown = false;
            ent.Comp.Hit = null;
            return;
        }

        if (ent.Comp.Thrown && ent.Comp.Hit == null)
        {
            if (HasComp<ThrownItemComponent>(ent))
                return;

            ent.Comp.SettledBy ??= now + SettleTime;
            if (now < ent.Comp.SettledBy && TryComp<PhysicsComponent>(ent, out var physics) && physics.LinearVelocity.Length() > StillSpeed)
                return;
        }

        Land(ent);
    }

    private void Land(Entity<WGHeldNymphComponent> ent)
    {
        var held = ent.Comp;
        var where = _transform.GetMoverCoordinates(ent);
        if (!Unwrap(ent, where) || !_mobState.IsAlive(held.Nymph))
            return;

        if (!TryComp<WGNymphThrowerComponent>(held.Diona, out var thrower))
            return;

        if (held.Thrown && Perform(held, (held.Diona, thrower), where) && held.Order == WGNymphOrder.Cling)
            return;

        GoHome(held.Nymph, held.Diona, held.Order);
    }

    /// <summary>Does what it was told where it landed. False if there was nothing to do.</summary>
    private bool Perform(WGHeldNymphComponent held, Entity<WGNymphThrowerComponent> diona, EntityCoordinates where)
    {
        var nymph = held.Nymph;
        // Measured from where the thrower's floor is now. A throw may slide on a little.
        if (!held.From.IsValid(EntityManager) || !_transform.InRange(where, held.From, diona.Comp.Range + 0.5f))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-throw-too-far"), nymph);
            return false;
        }

        if (_timing.CurTime < diona.Comp.NextTrick)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-throw-tired"), nymph);
            return false;
        }

        // A throw stops flying short of where it is aimed and slides the rest, so one aimed at a person mostly ends at their feet without a hit.
        var person = held.Hit ?? PersonAt(where, held);
        var done = held.Order == WGNymphOrder.Cling
            ? person is { } leg && TryCling(nymph, leg, diona)
            : person is { } head && (held.Hit != null || SoftHatOf(head, diona) != null)
                ? TryTakeHat(nymph, head, diona)
                : TryFetch(nymph, where, diona);
        if (done)
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(nymph):entity} of {ToPrettyString(diona):player}, thrown by {ToPrettyString(held.Thrower):user}, did as told: {held.Order} on {ToPrettyString(person):target}");

        return done;
    }

    /// <summary>Whoever stands where a nymph came to rest, other than its Diona and whoever threw it.</summary>
    private EntityUid? PersonAt(EntityCoordinates where, WGHeldNymphComponent held)
    {
        var middle = _transform.ToMapCoordinates(where).Position;
        return _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(where, FeetRange)
            .Where(person => person.Owner != held.Diona && person.Owner != held.Thrower && IsPerson(person))
            .OrderBy(person => Vector2.Distance(_transform.GetWorldPosition(person.Owner), middle))
            .Select(person => (EntityUid?) person.Owner)
            .FirstOrDefault();
    }

    #endregion

    #region Fetching

    /// <summary>Picks up the nearest small loose thing.</summary>
    public bool TryFetch(EntityUid nymph, EntityCoordinates where, Entity<WGNymphThrowerComponent> diona)
    {
        var middle = _transform.ToMapCoordinates(where).Position;
        var loot = _lookup.GetEntitiesInRange<ItemComponent>(where, diona.Comp.Reach, LookupFlags.Dynamic | LookupFlags.Sundries)
            .Where(item => _sent.IsSmallAndLoose(item, diona.Comp.MaxSize) && !IsWeapon(item) && !HasComp<WGHeldNymphComponent>(item)
                           && _interaction.InRangeUnobstructed(nymph, item.Owner, diona.Comp.Reach + 0.5f))
            .OrderBy(item => Vector2.Distance(_transform.GetWorldPosition(item.Owner), middle))
            .Select(item => (EntityUid?) item.Owner)
            .FirstOrDefault();

        if (loot is not { } found || !Load(nymph, found))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-throw-nothing"), nymph);
            return false;
        }

        diona.Comp.NextTrick = _timing.CurTime + diona.Comp.TrickWait;
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-fetched", ("item", found)), nymph, PopupType.Medium);
        return true;
    }

    /// <summary>Takes the hat off someone's head, if it is no more than a hat.</summary>
    public bool TryTakeHat(EntityUid nymph, EntityUid person, Entity<WGNymphThrowerComponent> diona)
    {
        if (person == diona.Owner || SoftHatOf(person, diona) is not { } hat || !ComesOff(nymph, person, hat)
            || !_inventory.TryUnequip(nymph, person, "head", silent: true, force: true))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-throw-no-hat"), nymph);
            return false;
        }

        if (!Load(nymph, hat))
            return false;

        diona.Comp.NextTrick = _timing.CurTime + diona.Comp.TrickWait;
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-hat", ("user", Identity.Entity(person, EntityManager)), ("item", hat)), person, PopupType.MediumCaution);
        return true;
    }

    private EntityUid? SoftHatOf(EntityUid person, Entity<WGNymphThrowerComponent> diona)
    {
        return _inventory.TryGetSlotEntity(person, "head", out var worn) && worn is { } hat && IsSoftHat(hat, diona.Comp.MaxHat) ? hat : null;
    }

    /// <summary>
    /// Whether a hat can come off a head. The inventory asks the same and one thing more, that whoever takes it has hands and is stripping the
    /// wearer, which a nymph never does.
    /// </summary>
    private bool ComesOff(EntityUid nymph, EntityUid person, EntityUid hat)
    {
        if (!_interaction.InRangeUnobstructed(nymph, person) || !_inventory.TryGetSlotContainer(person, "head", out var container, out var slot)
            || !_containers.CanRemove(hat, container))
            return false;

        var taking = new IsUnequippingAttemptEvent(nymph, person, hat, slot);
        RaiseLocalEvent(person, taking);
        var leaving = new BeingUnequippedAttemptEvent(nymph, person, hat, slot);
        RaiseLocalEvent(hat, leaving);
        return !taking.Cancelled && !leaving.Cancelled;
    }

    /// <summary>A hat worn for looks: nothing that armours, seals, hides the face, guards the eyes or is part of a suit.</summary>
    public bool IsSoftHat(EntityUid hat, ProtoId<ItemSizePrototype> size)
    {
        return TryComp<ClothingComponent>(hat, out var clothing) && clothing.Slots.HasFlag(SlotFlags.HEAD) && TryComp<ItemComponent>(hat, out var item)
               && _items.GetSizePrototype(item.Size) <= _items.GetSizePrototype(size)
               && !HasComp<ArmorComponent>(hat) && !HasComp<PressureProtectionComponent>(hat) && !HasComp<IdentityBlockerComponent>(hat)
               && !HasComp<IngestionBlockerComponent>(hat)
               && !HasComp<BreathToolComponent>(hat) && !HasComp<EyeProtectionComponent>(hat) && !HasComp<FlashImmunityComponent>(hat)
               && !HasComp<AttachedClothingComponent>(hat) && !HasComp<UnremoveableComponent>(hat) && !IsWeapon(hat) && !_sent.HoldsCard(hat) && !_caches.HoldsSomeone(hat);
    }

    private bool IsWeapon(EntityUid item)
    {
        return HasComp<GunComponent>(item) || TryComp<MeleeWeaponComponent>(item, out var melee) && melee.Damage.GetTotal() > WeaponDamage;
    }

    private bool Load(EntityUid nymph, EntityUid item)
    {
        if (!_containers.Insert(item, _containers.EnsureContainer<ContainerSlot>(nymph, WGSentNymphComponent.Mouth)))
            return false;

        var load = EnsureComp<WGNymphLoadComponent>(nymph);
        load.Item = MetaData(item).EntityPrototype?.ID;
        Dirty(nymph, load);
        return true;
    }

    /// <summary>However it came to let go of the thing, it is no longer drawn with it.</summary>
    private void OnUnloaded(Entity<WGNymphLoadComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == WGSentNymphComponent.Mouth && !TerminatingOrDeleted(ent))
            RemComp<WGNymphLoadComponent>(ent);
    }

    #endregion

    #region The way home

    private void GoHome(EntityUid nymph, EntityUid diona, WGNymphOrder order)
    {
        if (TerminatingOrDeleted(nymph))
            return;

        if (!IsPartOf(nymph, diona) || !TryComp<WGNymphThrowerComponent>(diona, out var thrower))
        {
            // Whoever it was part of may be in another body by now.
            _crowd.SendHome(nymph);
            return;
        }

        var errand = EnsureComp<WGNymphErrandComponent>(nymph);
        errand.Diona = diona;
        errand.Order = order;
        errand.Until = _timing.CurTime + thrower.WalkTime;
        _crowd.ComeRightUp(nymph);
        _crowd.WalkTo(nymph, diona);
    }

    private void EndErrand(EntityUid nymph)
    {
        if (!HasComp<WGNymphErrandComponent>(nymph))
            return;

        _sent.DropCarried(nymph);
        _crowd.StopWalking(nymph);
        RemComp<WGNymphErrandComponent>(nymph);
    }

    private void RunErrand(Entity<WGNymphErrandComponent> ent, TimeSpan now)
    {
        var diona = ent.Comp.Diona;
        if (TerminatingOrDeleted(ent) || !_mobState.IsAlive(ent))
            return;

        if (!IsPartOf(ent, diona))
        {
            EndErrand(ent);
            _crowd.SendHome(ent);
            return;
        }

        // Bagged, or on somebody's arm.
        var xform = Transform(ent);
        if (_containers.IsEntityInContainer(ent) || xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid)
            return;

        if (now >= ent.Comp.Until)
        {
            EndErrand(ent);
            _popup.PopupEntity(Loc.GetString("wg-diona-throw-lost-way"), diona, diona, PopupType.MediumCaution);
            return;
        }

        // Whoever looks through it walks it home themselves.
        if (HasComp<ActorComponent>(ent) || HasComp<StunnedComponent>(ent) || !_mobState.IsAlive(diona) || _containers.IsEntityInContainer(diona)
            || !_transform.InRange(xform.Coordinates, Transform(diona).Coordinates, HomeRange)
            || !_interaction.InRangeUnobstructed(ent.Owner, diona, HomeRange + 0.3f))
            return;

        Arrive(ent, diona);
    }

    private void Arrive(EntityUid nymph, EntityUid diona)
    {
        if (_containers.TryGetContainer(nymph, WGSentNymphComponent.Mouth, out var mouth))
        {
            foreach (var item in mouth.ContainedEntities.ToArray())
            {
                if (!_containers.Remove(item, mouth, destination: _transform.GetMoverCoordinates(diona)))
                    continue;

                _hands.PickupOrDrop(diona, item);
                _popup.PopupEntity(Loc.GetString("wg-diona-throw-brought", ("user", Identity.Entity(diona, EntityManager)), ("item", item)), diona);
            }
        }

        EndErrand(nymph);
        Absorb(diona, nymph);
    }

    /// <summary>Has a nymph climb back into its Diona, whichever kind it is.</summary>
    private bool Absorb(EntityUid diona, EntityUid nymph)
    {
        if (HasComp<WGSentNymphComponent>(nymph))
            return TryComp<WGNymphSenderComponent>(diona, out var sender) && sender.Out == nymph && _sent.TryTakeBack((diona, sender));

        return TryComp<WGCrowdComponent>(diona, out var crowd) && _crowd.TakeIn((diona, crowd), nymph);
    }

    private void OnErrandVerbs(Entity<WGNymphErrandComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || args.User == ent.Owner || !_mobState.IsAlive(ent))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-diona-throw-verb-grab"),
            Message = Loc.GetString("wg-diona-throw-verb-grab-message"),
            Act = () => TryGrab(user, ent),
        });
    }

    /// <summary>Snatches a nymph off the floor as it runs. It drops what it carried.</summary>
    public bool TryGrab(EntityUid user, Entity<WGNymphErrandComponent> nymph)
    {
        if (!_hands.TryGetEmptyHand(user, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-throw-refuse-hand"), nymph, user);
            return false;
        }

        var (diona, order) = (nymph.Comp.Diona, nymph.Comp.Order);
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-grabbed", ("user", Identity.Entity(user, EntityManager))), user, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user):player} grabbed {ToPrettyString(nymph):entity}");
        Wrap(nymph, diona, order, user);
        return true;
    }

    private void OnErrandMobState(Entity<WGNymphErrandComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            _sent.DropCarried(ent);
    }

    /// <summary>Whatever becomes of the nymph, what it ran off with isn't its own.</summary>
    private void OnErrandGone(Entity<WGNymphErrandComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TerminatingOrDeleted(Transform(ent).ParentUid))
            _sent.DropCarried(ent);
    }

    #endregion

    #region On a leg

    private bool IsPerson(EntityUid uid)
    {
        return HasComp<HumanoidAppearanceComponent>(uid) && _mobState.IsAlive(uid);
    }

    /// <summary>Wraps a nymph round someone's leg.</summary>
    public bool TryCling(EntityUid nymph, EntityUid person, Entity<WGNymphThrowerComponent> diona)
    {
        var now = _timing.CurTime;
        if (person == diona.Owner || !IsPerson(person) || HasComp<WGClungToComponent>(person)
            || TryComp<WGClingWaitComponent>(person, out var wait) && now < wait.Until)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-throw-no-leg"), nymph);
            return false;
        }

        // Drawn over whoever it hangs on, whatever that person looks like, or doesn't.
        var leg = _containers.EnsureContainer<ContainerSlot>(person, WGClungToComponent.Leg);
        leg.ShowContents = true;
        if (!_containers.Insert(nymph, leg))
            return false;

        var clung = EnsureComp<WGClungToComponent>(person);
        clung.Nymph = nymph;
        clung.Diona = diona;
        clung.Order = WGNymphOrder.Cling;
        clung.Until = now + diona.Comp.ClingTime;
        clung.NextChirp = now;
        clung.Slowdown = diona.Comp.ClingSlowdown;
        Dirty(person, clung);
        EnsureComp<WGClingWaitComponent>(person).Until = now + diona.Comp.ClingWait;
        diona.Comp.NextTrick = now + diona.Comp.TrickWait;
        _speed.RefreshMovementSpeedModifiers(person);
        _alerts.ShowAlert(person, LegAlert, cooldown: (now, clung.Until), autoRemove: true);
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-clung", ("user", Identity.Entity(person, EntityManager))), person, PopupType.MediumCaution);
        return true;
    }

    /// <summary>Takes a nymph off a leg: into someone's hand, or to the floor and on its way home.</summary>
    private void LetGo(Entity<WGClungToComponent> ent, EntityUid? taker)
    {
        var (nymph, diona, order) = (ent.Comp.Nymph, ent.Comp.Diona, ent.Comp.Order);
        var paused = Paused(ent);
        // The slowdown counts for as long as the component is there.
        ent.Comp.Slowdown = 0f;
        _speed.RefreshMovementSpeedModifiers(ent);
        _alerts.ClearAlert(ent, LegAlert);
        RemComp<WGClungToComponent>(ent);
        if (TerminatingOrDeleted(nymph) || !_containers.TryGetContainer(ent, WGClungToComponent.Leg, out var leg) || !leg.Contains(nymph))
            return;

        // Someone put away for good leaves it no way home.
        var where = _transform.GetMoverCoordinates(paused && !TerminatingOrDeleted(diona) ? diona : ent.Owner);
        if (!_containers.Remove(nymph, leg, destination: where))
            return;

        if (taker is { } hand)
            Wrap(nymph, diona, order, hand);
        else
            GoHome(nymph, diona, order);
    }

    private void OnLegVerbs(Entity<WGClungToComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-diona-throw-verb-pull"),
            Message = Loc.GetString("wg-diona-throw-verb-pull-message"),
            Priority = 5,
            Act = () => TryPullOff(user, ent),
        });
    }

    private void OnLegAlert(Entity<WGClungToComponent> ent, ref WGPullOffNymphAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryPullOff(ent, ent);
    }

    /// <summary>Starts pulling a nymph off a leg, one's own or another's. Walking on doesn't stop it.</summary>
    public bool TryPullOff(EntityUid user, Entity<WGClungToComponent> person)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, PullOffTime, new WGPullOffNymphDoAfterEvent(), person, target: person)
        {
            DistanceThreshold = 2f,
            BreakOnWeightlessMove = false,
            BreakOnHandChange = false,
            MultiplyDelay = false,
        });
    }

    private void OnPulledOff(Entity<WGClungToComponent> ent, ref WGPullOffNymphDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var user = args.User;
        _popup.PopupEntity(Loc.GetString("wg-diona-throw-pulled-off", ("user", Identity.Entity(user, EntityManager))), ent, PopupType.Medium);
        LetGo(ent, _hands.TryGetEmptyHand(user, out _) ? user : null);
    }

    private void OnLegExamined(Entity<WGClungToComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-diona-throw-examine-leg", ("user", Identity.Entity(ent, EntityManager))));
    }

    private void OnLegGibbed(Entity<WGClungToComponent> ent, ref BeforeGibbedEvent args)
    {
        LetGo(ent, null);
    }

    private void OnLegGone(Entity<WGClungToComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TerminatingOrDeleted(Transform(ent).ParentUid) || !_containers.TryGetContainer(ent, WGClungToComponent.Leg, out var leg) || !leg.Contains(ent.Comp.Nymph))
            return;

        if (_containers.Remove(ent.Comp.Nymph, leg, destination: _transform.GetMoverCoordinates(ent)))
            GoHome(ent.Comp.Nymph, ent.Comp.Diona, ent.Comp.Order);
    }

    private void OnWaitRejuvenate(Entity<WGClingWaitComponent> ent, ref RejuvenateEvent args)
    {
        RemCompDeferred<WGClingWaitComponent>(ent);
    }

    #endregion
}