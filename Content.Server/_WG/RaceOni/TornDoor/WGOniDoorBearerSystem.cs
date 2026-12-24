using System.Numerics;
using Content.Server._WG.RaceOni.OpenHands;
using Content.Server.Hands.Systems;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.TornDoor;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.TornDoor;

/// <summary>
/// A torn door in someone's arms: it takes the blows and shots from the side it faces until it falls apart, it can shove one
/// person back, and dropped it stands on the floor as cover. It sits in a container of its own on the bearer, so it is one
/// thing throughout and keeps its damage.
/// </summary>
public sealed partial class WGOniDoorBearerSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtual = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGOniFeatSystem _feats = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGPersonMoveSystem _move = default!;

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/shield-halved.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniTornDoorComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGOniDoorTearerComponent, WGOniLiftDoorDoAfterEvent>(OnLifted);
        SubscribeLocalEvent<WGOniDoorTearerComponent, WGOniShoveDoorDoAfterEvent>(OnShoveDone);
        SubscribeLocalEvent<WGOniDoorBearerComponent, DamageModifyEvent>(OnDamaged);
        SubscribeLocalEvent<WGOniDoorBearerComponent, BeforeStaminaDamageEvent>(OnTired);
        SubscribeLocalEvent<WGOniDoorBearerComponent, VirtualItemDeletedEvent>(OnHandFreed);
        SubscribeLocalEvent<WGOniDoorBearerComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGOniDoorBearerComponent, DisarmedEvent>(OnDisarmed, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGOniDoorBearerComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeNetworkEvent<WGOniDoorShoveRequestEvent>(OnShoveRequest);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGOniDoorBearerComponent, WGOniDoorTearerComponent>();
        while (query.MoveNext(out var uid, out var comp, out var tearer))
        {
            if (!_strength.CanKeep(uid) || _strength.IsHeldByOthers(uid))
            {
                SetDown((uid, comp));
                continue;
            }

            var turn = Angle.ShortestDistance(comp.Facing, _transform.GetWorldRotation(uid)).Theta;
            if (Math.Abs(turn) < 0.01)
                continue;

            var most = MathHelper.DegreesToRadians(tearer.TurnSpeed) * frameTime;
            comp.Facing = (comp.Facing + new Angle(Math.Clamp(turn, -most, most))).Reduced();
            Dirty(uid, comp);
        }
    }

    #region Taking it up and setting it down

    private void OnGetVerbs(Entity<WGOniTornDoorComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || ent.Comp.Bearer != null || !TryComp<WGOniDoorTearerComponent>(args.User, out var tearer))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Act = () => TryStartLift((user, tearer), ent),
            Text = Loc.GetString("wg-oni-torn-verb-lift"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Begins to pick a torn door up from the floor, or says why not.</summary>
    public bool TryStartLift(Entity<WGOniDoorTearerComponent> ent, Entity<WGOniTornDoorComponent> door)
    {
        if (!_strength.CanBegin(ent, 0f, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.LiftTime, new WGOniLiftDoorDoAfterEvent(), ent, door)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        });
    }

    private void OnLifted(Entity<WGOniDoorTearerComponent> ent, ref WGOniLiftDoorDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } door || !TryComp<WGOniTornDoorComponent>(door, out var torn) || torn.Bearer != null)
            return;

        args.Handled = true;
        if (!_strength.CanBegin(ent, 0f, out var reason) || !_strength.Strain(ent, ent.Comp.Stamina))
        {
            _popup.PopupEntity(Loc.GetString(reason ?? "wg-oni-refuse-tired"), ent, ent);
            return;
        }

        TryTake(ent, (door, torn));
    }

    /// <summary>Puts a torn door in someone's arms.</summary>
    public bool TryTake(Entity<WGOniDoorTearerComponent> ent, Entity<WGOniTornDoorComponent> door)
    {
        // The frame is the one thing they can still reach for, to put the door back.
        if (!_feats.TryBegin(ent, rooted: false, partner: TerminatingOrDeleted(door.Comp.Frame) ? null : door.Comp.Frame))
            return false;

        var slot = _containers.EnsureContainer<ContainerSlot>(ent, WGOniDoorBearerComponent.ContainerId);
        slot.ShowContents = true;
        slot.OccludesLight = false;
        _transform.Unanchor(door);

        var bearer = EnsureComp<WGOniDoorBearerComponent>(ent);
        bearer.Door = door;
        bearer.Speed = ent.Comp.Speed;
        bearer.Facing = _transform.GetWorldRotation(ent);
        Dirty(ent, bearer);
        door.Comp.Bearer = ent;
        Dirty(door);

        if (!_containers.Insert(door.Owner, slot))
        {
            End((ent.Owner, bearer), door);
            return false;
        }

        if (!_virtual.TrySpawnVirtualItemInHand(door, ent) || !_virtual.TrySpawnVirtualItemInHand(door, ent))
        {
            SetDown((ent.Owner, bearer));
            return false;
        }

        _movement.RefreshMovementSpeedModifiers(ent);
        return true;
    }

    /// <summary>
    /// The bearer lets go, and the door stands on the edge of their own tile that it faced, with them right behind it.
    /// </summary>
    public void SetDown(Entity<WGOniDoorBearerComponent> ent)
    {
        var door = ent.Comp.Door;
        var facing = ent.Comp.Facing;
        var spot = _transform.GetMoverCoordinates(ent);
        if (!_containers.TryGetContainer(ent, WGOniDoorBearerComponent.ContainerId, out var slot) || !slot.Contains(door))
        {
            End(ent, door);
            return;
        }

        if (!_containers.Remove(door, slot, force: true, destination: spot))
            return;

        Lay(door, spot, facing);
        if (TryComp<WGOniDoorTearerComponent>(ent, out var tearer))
            _audio.PlayPvs(tearer.DropSound, door);

        _popup.PopupEntity(Loc.GetString("wg-oni-torn-down", ("user", Identity.Entity(ent, EntityManager))), door, PopupType.Medium);
    }

    /// <summary>Stands a door on the floor as cover. With no floor there it is just loose.</summary>
    public void Lay(EntityUid door, EntityCoordinates spot, Angle facing)
    {
        _transform.SetCoordinates(door, spot);
        if (Transform(door).GridUid is not { } grid || !_transform.AnchorEntity(door))
            return;

        _transform.SetLocalRotation(door, (facing - _transform.GetWorldRotation(grid)).GetCardinalDir().ToAngle());
    }

    /// <summary>A door goes back into its frame, out of whoever's arms it is in.</summary>
    public void TakeAway(EntityUid door)
    {
        if (TryComp<WGOniTornDoorComponent>(door, out var torn) && torn.Bearer is { } uid && TryComp<WGOniDoorBearerComponent>(uid, out var bearer))
            End((uid, bearer), door);

        QueueDel(door);
    }

    /// <summary>Tidies up once the door is out of their arms, however it left them.</summary>
    private void End(Entity<WGOniDoorBearerComponent> ent, EntityUid door)
    {
        if (!TerminatingOrDeleted(door) && TryComp<WGOniTornDoorComponent>(door, out var torn))
        {
            torn.Bearer = null;
            Dirty(door, torn);
        }

        if (TerminatingOrDeleted(ent))
            return;

        // This goes first, so the empty hands don't come back here.
        RemComp<WGOniDoorBearerComponent>(ent);
        _feats.End(ent);
        _virtual.DeleteInHandsMatching(ent, door);
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnRemoved(Entity<WGOniDoorBearerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != WGOniDoorBearerComponent.ContainerId)
            return;

        if (!TerminatingOrDeleted(ent) && (TerminatingOrDeleted(args.Entity) || EntityManager.IsQueuedForDeletion(args.Entity)))
            _popup.PopupEntity(Loc.GetString("wg-oni-torn-broken", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.LargeCaution);

        End(ent, args.Entity);
    }

    private void OnHandFreed(Entity<WGOniDoorBearerComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.User == ent.Owner && args.BlockingEntity == ent.Comp.Door)
            SetDown(ent);
    }

    private void OnDisarmed(Entity<WGOniDoorBearerComponent> ent, ref DisarmedEvent args)
    {
        if (!args.Handled)
            SetDown(ent);
    }

    private void OnDetached(Entity<WGOniDoorBearerComponent> ent, ref PlayerDetachedEvent args)
    {
        SetDown(ent);
    }

    #endregion

    #region Behind it

    /// <summary>
    /// Whatever the door can stop goes into the door instead, if it came from the side the door faces. What comes from
    /// nowhere in particular, such as fire on the ground or a blast, passes it by.
    /// </summary>
    private void OnDamaged(Entity<WGOniDoorBearerComponent> ent, ref DamageModifyEvent args)
    {
        if (!TryComp<WGOniTornDoorComponent>(ent.Comp.Door, out var door) || !TryComp<WGOniDoorTearerComponent>(ent, out var tearer)
            || _melee.IncomingDirection(ent, args.Tool, args.Origin) is not { } from || !Covers(ent, from, tearer.Arc))
            return;

        // What reaches this point went through the bearer's own skin already. The door has to take the whole blow.
        DamageModifierSet? skin = null;
        if (TryComp<DamageableComponent>(ent, out var body) && _proto.TryIndex(body.DamageModifierSetId, out var set))
            skin = DamageSpecifier.PenetrateArmor(set, args.ArmorPenetration);

        var taken = new DamageSpecifier();
        var left = new DamageSpecifier(args.Damage);
        foreach (var (type, amount) in args.OriginalDamage.DamageDict)
        {
            if (amount <= FixedPoint2.Zero || !door.Stops.Contains(type))
                continue;

            taken.DamageDict[type] = skin == null ? amount : Unsoftened(skin, type, amount);
            left.DamageDict[type] = FixedPoint2.Zero;
        }

        if (taken.Empty)
            return;

        args.Damage = left;
        _damage.TryChangeDamage(ent.Comp.Door, taken, origin: args.Origin);
    }

    /// <summary>What a blow was before a body's own resistances took their share.</summary>
    private static FixedPoint2 Unsoftened(DamageModifierSet skin, string type, FixedPoint2 amount)
    {
        var whole = amount.Float();
        if (skin.Coefficients.TryGetValue(type, out var share) && share > 0f)
            whole /= share;

        return FixedPoint2.New(whole + MathF.Max(skin.FlatReduction.GetValueOrDefault(type), 0f));
    }

    /// <summary>
    /// What tires instead of wounding, such as a disabler or a stun baton, goes into the door too and wears it down. A shove
    /// names no tool, and the bearer's own strain names nobody.
    /// </summary>
    private void OnTired(Entity<WGOniDoorBearerComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (args.Cancelled || args.Value <= 0f || args.Source is not { } source || source == ent.Owner
            || args.With == null && !HasComp<ProjectileComponent>(source) && !HasComp<ThrownItemComponent>(source)
            || !TryComp<WGOniTornDoorComponent>(ent.Comp.Door, out var door) || !TryComp<WGOniDoorTearerComponent>(ent, out var tearer)
            || _melee.IncomingDirection(ent, args.With ?? source, source) is not { } from || !Covers(ent, from, tearer.Arc))
            return;

        var wear = new DamageSpecifier();
        wear.DamageDict[Blunt] = FixedPoint2.New(args.Value * door.StaminaWear);
        args.Cancelled = true;
        _damage.TryChangeDamage(ent.Comp.Door, wear, origin: source);
    }

    private static bool Covers(Entity<WGOniDoorBearerComponent> ent, Vector2 from, float arc)
    {
        return from.LengthSquared() > 1e-6f
               && Vector2.Dot(ent.Comp.Facing.ToWorldVec(), Vector2.Normalize(from)) >= MathF.Cos(MathHelper.DegreesToRadians(arc) / 2f);
    }

    private void OnShoveRequest(WGOniDoorShoveRequestEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is { } user && TryComp<WGOniDoorBearerComponent>(user, out var bearer))
            TryShove((user, bearer));
    }

    /// <summary>Draws the door back for all to see, and a moment later shoves with it.</summary>
    public bool TryShove(Entity<WGOniDoorBearerComponent> ent)
    {
        if (!TryComp<WGOniDoorTearerComponent>(ent, out var tearer) || _timing.CurTime < ent.Comp.ShoveReady || !_strength.CanKeep(ent))
            return false;

        if (!_strength.Strain(ent, tearer.ShoveStamina))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-refuse-tired"), ent, ent);
            return false;
        }

        ent.Comp.ShoveReady = _timing.CurTime + tearer.ShoveCooldown;
        _popup.PopupEntity(Loc.GetString("wg-oni-torn-shove", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.SmallCaution);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, tearer.ShoveTime, new WGOniShoveDoorDoAfterEvent(), ent)
        {
            NeedHand = false,
            MultiplyDelay = false,
            BreakOnMove = false,
        });
    }

    private void OnShoveDone(Entity<WGOniDoorTearerComponent> ent, ref WGOniShoveDoorDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !TryComp<WGOniDoorBearerComponent>(ent, out var bearer))
            return;

        args.Handled = true;
        _audio.PlayPvs(ent.Comp.ShoveSound, ent);
        var here = _transform.GetWorldPosition(ent);
        EntityUid? nearest = null;
        var best = float.MaxValue;
        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, ent.Comp.ShoveReach))
        {
            var way = _transform.GetWorldPosition(other) - here;
            if (other.Owner == ent.Owner || way.Length() >= best || !Covers((ent.Owner, bearer), way, ent.Comp.Arc)
                || !_interaction.InRangeUnobstructed(ent.Owner, other.Owner, ent.Comp.ShoveReach + 0.5f))
                continue;

            nearest = other;
            best = way.Length();
        }

        if (nearest is { } target)
            _move.TrySend(ent, target, bearer.Facing.ToWorldVec(), ent.Comp.ShoveDistance, ent.Comp.ShoveSpeed);
    }

    #endregion
}
