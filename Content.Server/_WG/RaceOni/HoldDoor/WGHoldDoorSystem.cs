using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Hands.Systems;
using Content.Shared._WG.BlastDoors;
using Content.Shared._WG.RaceOni.HoldDoor;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Prying.Components;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.HoldDoor;

/// <summary>
/// Raises a fire shutter and keeps it up for as long as someone stands in the gap and has the stamina. The door is really
/// open, so air goes through it. The hold lives on the door, which checks its holders every tick, so it ends whatever
/// became of them. An airlock is only pried open, for free: a dead one stays open and a powered one shuts by itself.
/// </summary>
public sealed partial class WGHoldDoorSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtual = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    /// <summary>How far from the middle of the doorway still counts as in the gap, in tiles.</summary>
    private const float GapRadius = 0.75f;

    /// <summary>How far the holder can stand from the middle of the doorway before stepping into it, in tiles.</summary>
    private const float StepRange = 1.5f;

    /// <summary>Half the width that has to be clear for that step, in tiles. Keeps it from cutting a corner between two walls.</summary>
    private const float StepWidth = 0.25f;

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>How long a door gets to open before its holder gives up.</summary>
    private static readonly TimeSpan OpenTime = TimeSpan.FromSeconds(3);

    /// <summary>How often a door that was let go of tries to shut.</summary>
    private static readonly TimeSpan ShutInterval = TimeSpan.FromSeconds(0.5);

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/arrow-up.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDoorHolderComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGDoorHolderComponent, WGRaiseDoorDoAfterEvent>(OnRaised);
        SubscribeLocalEvent<WGHoldingDoorComponent, VirtualItemDeletedEvent>(OnHandFreed);
        // Ahead of the hands, so letting go is what a shove does first.
        SubscribeLocalEvent<WGHoldingDoorComponent, DisarmedEvent>(OnShoved, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGHoldingDoorComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<WGHoldingDoorComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<WGHeldDoorComponent, ComponentShutdown>(OnDoorShutdown);
        SubscribeLocalEvent<WGDoorComingDownComponent, DoorStateChangedEvent>(OnStateChanged);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var held = EntityQueryEnumerator<WGHeldDoorComponent>();
        while (held.MoveNext(out var uid, out var comp))
        {
            CheckHolders((uid, comp));
        }

        var falling = EntityQueryEnumerator<WGDoorComingDownComponent, DoorComponent>();
        while (falling.MoveNext(out var uid, out var comp, out var door))
        {
            if (_timing.CurTime < comp.Next)
                continue;

            comp.Next = _timing.CurTime + ShutInterval;
            BringDown((uid, comp), door);
        }
    }

    #region Raising

    private void OnGetVerbs(Entity<WGDoorHolderComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var door = args.Target;
        if (!args.CanInteract || !args.CanAccess || !IsLiftable(door))
            return;

        if (HasComp<AirlockComponent>(door))
        {
            if (Comp<DoorComponent>(door).State is DoorState.Open or DoorState.Opening)
                return;

            args.Verbs.Add(new InnateVerb
            {
                Act = () => TryStart(ent, door),
                Text = Loc.GetString("wg-oni-door-verb-pry"),
                Message = Loc.GetString("wg-oni-door-verb-pry-desc"),
                Icon = VerbIcon,
            });
            return;
        }

        if (TryComp<WGHoldingDoorComponent>(ent, out var holding) && holding.Door == door)
        {
            args.Verbs.Add(new InnateVerb
            {
                Act = () => LetGo((ent.Owner, holding)),
                Text = Loc.GetString("wg-oni-door-verb-drop"),
                Icon = VerbIcon,
            });
            return;
        }

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStart(ent, door),
            Text = Loc.GetString("wg-oni-door-verb"),
            Message = Loc.GetString("wg-oni-door-verb-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Fire shutters and airlocks of the kind bare hands can pry when they are dead. Never a blast door.</summary>
    private bool IsLiftable(EntityUid uid)
    {
        return HasComp<DoorComponent>(uid) && (HasComp<FirelockComponent>(uid) || HasComp<AirlockComponent>(uid))
               && HasComp<PryUnpoweredComponent>(uid) && !HasComp<WGCrushingDoorComponent>(uid);
    }

    /// <summary>Begins to raise a shutter or pry an airlock, or tells the holder why not.</summary>
    public bool TryStart(Entity<WGDoorHolderComponent> ent, EntityUid door)
    {
        var pry = TryComp<AirlockComponent>(door, out var airlock);
        if (pry ? !CanPry(ent, door, out var reason) : !CanHold(ent, door, out reason))
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        var time = airlock == null ? ent.Comp.RaiseTime : airlock.Powered ? ent.Comp.PoweredPryTime : ent.Comp.PryTime;
        var args = new DoAfterArgs(EntityManager, ent, time, new WGRaiseDoorDoAfterEvent(), ent, door)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString(pry ? "wg-oni-door-pry-start" : "wg-oni-door-start", ("user", Identity.Entity(ent, EntityManager)), ("door", door)), ent);
        return true;
    }

    private void OnRaised(Entity<WGDoorHolderComponent> ent, ref WGRaiseDoorDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } door)
            return;

        args.Handled = true;
        if (HasComp<AirlockComponent>(door))
            TryPry(ent, door);
        else
            TryHold(ent, door);
    }

    /// <summary>Pries an airlock open at once, checking everything again.</summary>
    public bool TryPry(Entity<WGDoorHolderComponent> ent, EntityUid door)
    {
        if (!CanPry(ent, door, out var reason))
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        _doors.StartOpening(door, user: ent);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} pried {ToPrettyString(door):entity} open with bare hands");
        return true;
    }

    /// <summary>Whether someone can pry this airlock open now, and if not, the line that says why. Power doesn't stop them.</summary>
    public bool CanPry(Entity<WGDoorHolderComponent> ent, EntityUid door, [NotNullWhen(false)] out string? reason)
    {
        if (!_strength.CanBegin(ent, 0f, out var refusal))
        {
            reason = Loc.GetString(refusal);
            return false;
        }

        var locked = Lock(door, ent, true);
        if (locked == null && (!HasComp<AirlockComponent>(door) || Comp<DoorComponent>(door).State is DoorState.Open or DoorState.Opening))
            locked = "wg-oni-door-refuse-stuck";

        reason = locked == null ? null : Loc.GetString(locked, ("door", door));
        return reason == null;
    }

    /// <summary>Puts a door up at once and starts to hold it, checking everything again.</summary>
    public bool TryHold(Entity<WGDoorHolderComponent> ent, EntityUid door)
    {
        if (!CanHold(ent, door, out var reason))
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        if (!_virtual.TrySpawnVirtualItemInHand(door, ent) || !_virtual.TrySpawnVirtualItemInHand(door, ent))
        {
            _virtual.DeleteInHandsMatching(ent, door);
            return false;
        }

        var comp = Comp<DoorComponent>(door);
        if (!TryComp<WGHeldDoorComponent>(door, out var held))
        {
            held = AddComp<WGHeldDoorComponent>(door);
            held.ComesDown = comp.State != DoorState.Open || HasComp<WGDoorComingDownComponent>(door);
            RemComp<WGDoorComingDownComponent>(door);
        }

        held.Holders.Add(ent);

        var holding = EnsureComp<WGHoldingDoorComponent>(ent);
        holding.Door = door;
        holding.InGap = false;
        holding.GiveUp = _timing.CurTime + OpenTime;
        holding.NextStrain = _timing.CurTime + Second;

        if (comp.State is DoorState.Closed or DoorState.Closing or DoorState.Denying)
            _doors.StartOpening(door, comp, ent);

        _popup.PopupEntity(Loc.GetString("wg-oni-door-held", ("user", Identity.Entity(ent, EntityManager)), ("door", door)), ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} is holding {ToPrettyString(door):entity} open");
        return true;
    }

    /// <summary>Whether someone can hold this fire shutter now, and if not, the line that says why.</summary>
    public bool CanHold(Entity<WGDoorHolderComponent> ent, EntityUid door, [NotNullWhen(false)] out string? reason)
    {
        if (!_strength.CanBegin(ent, ent.Comp.Stamina, out var refusal))
        {
            reason = Loc.GetString(refusal);
            return false;
        }

        if (_timing.CurTime < ent.Comp.Ready)
        {
            reason = Loc.GetString("wg-oni-door-refuse-wait", ("seconds", (int) Math.Ceiling((ent.Comp.Ready - _timing.CurTime).TotalSeconds)));
            return false;
        }

        // Someone who is being dragged about can't plant their feet.
        if (TryComp<PullableComponent>(ent, out var pullable) && pullable.Puller != null)
        {
            reason = Loc.GetString("wg-oni-refuse-busy");
            return false;
        }

        var locked = HasComp<FirelockComponent>(door) ? Refusal(door, ent) : "wg-oni-door-refuse-stuck";
        if (locked != null)
        {
            reason = Loc.GetString(locked, ("door", door));
            return false;
        }

        if (!CanWalkTo(ent, door))
        {
            reason = Loc.GetString("wg-oni-door-refuse-reach");
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>
    /// What about a door stops it being held or torn out: a weld, a bolt, power, anything else that stops a crowbar, or
    /// something solid in the same doorway.
    /// </summary>
    public string? Refusal(EntityUid door, EntityUid user)
    {
        return Lock(door, user, false) ?? (IsDoorwayBlocked(door) ? "wg-oni-door-refuse-blocked" : null);
    }

    /// <summary>What keeps a door shut against strong hands, with or without the strength to beat its motor.</summary>
    private string? Lock(EntityUid door, EntityUid user, bool beatsPower)
    {
        if (TerminatingOrDeleted(door) || !IsLiftable(door) || !Transform(door).Anchored)
            return "wg-oni-door-refuse-stuck";

        var state = Comp<DoorComponent>(door).State;
        if (state == DoorState.Welded)
            return "wg-oni-door-refuse-welded";

        if (_doors.IsBolted(door))
            return "wg-oni-door-refuse-bolted";

        if (!beatsPower && TryComp<AirlockComponent>(door, out var airlock) && airlock.Powered)
            return "wg-oni-door-refuse-powered";

        var pry = new BeforePryEvent(user, beatsPower, false, true);
        RaiseLocalEvent(door, ref pry);
        return pry.Cancelled || state == DoorState.Emagging ? "wg-oni-door-refuse-stuck" : null;
    }

    /// <summary>
    /// Whether anything else a body would bump into is fixed in the doorway, such as a shut airlock under a fire shutter.
    /// Reaching for a shutter ignores what shares its tile, so this has to look for itself.
    /// </summary>
    private bool IsDoorwayBlocked(EntityUid door)
    {
        var frame = Transform(door);
        if (frame.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var tiles))
            return true;

        foreach (var other in _map.GetAnchoredEntities((grid, tiles), frame.Coordinates))
        {
            if (other != door && TryComp<PhysicsComponent>(other, out var body) && body.CanCollide && body.Hard
                && (body.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the way from where someone stands to the middle of the doorway is clear for a body, leaving out the door
    /// itself.
    /// </summary>
    private bool CanWalkTo(EntityUid user, EntityUid door)
    {
        var from = _transform.GetMapCoordinates(user);
        var gap = _transform.GetMapCoordinates(door);
        var way = gap.Position - from.Position;
        if (from.MapId != gap.MapId || way.Length() > StepRange)
            return false;

        if (way.Length() < 0.01f)
            return true;

        var side = Vector2.Normalize(new Vector2(-way.Y, way.X)) * StepWidth;
        return IsClear(Vector2.Zero) && IsClear(side) && IsClear(-side);

        bool IsClear(Vector2 offset)
        {
            return _interaction.InRangeUnobstructed(from.Offset(offset), gap.Offset(offset), StepRange + 0.1f,
                CollisionGroup.MobMask, uid => uid == user || uid == door);
        }
    }

    #endregion

    #region Holding

    private void CheckHolders(Entity<WGHeldDoorComponent> door)
    {
        foreach (var holder in door.Comp.Holders.ToArray())
        {
            if (TerminatingOrDeleted(holder) || !TryComp<WGHoldingDoorComponent>(holder, out var holding) || holding.Door != door.Owner)
                door.Comp.Holders.Remove(holder);
            else if (!CanStay((holder, holding), door, out var reason))
                LetGo((holder, holding), reason);
        }

        if (!door.Comp.Deleted && door.Comp.Holders.Count == 0)
            Release(door);
    }

    /// <summary>Whether someone still holds the door: they can, it can be, they are in the gap and not yet spent.</summary>
    private bool CanStay(Entity<WGHoldingDoorComponent> ent, EntityUid door, out string reason)
    {
        reason = "wg-oni-door-dropped";
        if (!_strength.CanKeep(ent) || Refusal(door, ent) != null || !StayInGap(ent, door))
            return false;

        if (_timing.CurTime < ent.Comp.NextStrain)
            return true;

        ent.Comp.NextStrain = _timing.CurTime + Second;
        reason = "wg-oni-door-spent";
        return !TryComp<WGDoorHolderComponent>(ent, out var strong) || _strength.Strain(ent, strong.Stamina);
    }

    /// <summary>Steps under the door once it is up, and from then on only checks that the holder stays there.</summary>
    private bool StayInGap(Entity<WGHoldingDoorComponent> ent, EntityUid door)
    {
        var frame = Transform(door);
        var xform = Transform(ent);
        if (!ent.Comp.InGap)
        {
            // Checked again on the tick of the step, as they may have moved while the door went up.
            if (!CanWalkTo(ent, door))
                return false;

            if (!TryComp<PhysicsComponent>(door, out var body) || body.CanCollide)
                return _timing.CurTime < ent.Comp.GiveUp;

            ent.Comp.InGap = true;
            _transform.SetCoordinates(ent, frame.Coordinates);
        }

        return xform.ParentUid == frame.ParentUid && (xform.LocalPosition - frame.LocalPosition).Length() <= GapRadius;
    }

    private void OnHandFreed(Entity<WGHoldingDoorComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.BlockingEntity == ent.Comp.Door)
            LetGo(ent);
    }

    private void OnShoved(Entity<WGHoldingDoorComponent> ent, ref DisarmedEvent args)
    {
        if (!args.Handled)
            LetGo(ent);
    }

    private void OnDowned(Entity<WGHoldingDoorComponent> ent, ref DownedEvent args)
    {
        LetGo(ent);
    }

    private void OnDetached(Entity<WGHoldingDoorComponent> ent, ref PlayerDetachedEvent args)
    {
        LetGo(ent);
    }

    /// <summary>Someone stops holding their door and has to rest their arms. The last one to let go brings it down.</summary>
    public void LetGo(Entity<WGHoldingDoorComponent> ent, string reason = "wg-oni-door-dropped")
    {
        var door = ent.Comp.Door;
        Free(ent, reason);
        if (!TryComp<WGHeldDoorComponent>(door, out var held))
            return;

        held.Holders.Remove(ent);
        if (held.Holders.Count == 0)
            Release((door, held));
    }

    /// <summary>The door itself is gone, and nobody is left holding thin air.</summary>
    private void OnDoorShutdown(Entity<WGHeldDoorComponent> ent, ref ComponentShutdown args)
    {
        foreach (var holder in ent.Comp.Holders)
        {
            if (TryComp<WGHoldingDoorComponent>(holder, out var holding) && holding.Door == ent.Owner)
                Free((holder, holding), "wg-oni-door-dropped");
        }
    }

    private void Free(Entity<WGHoldingDoorComponent> ent, string reason)
    {
        if (TerminatingOrDeleted(ent))
            return;

        // This goes first, so the empty hands don't come back here.
        RemComp<WGHoldingDoorComponent>(ent);
        _virtual.DeleteInHandsMatching(ent, ent.Comp.Door);
        if (TryComp<WGDoorHolderComponent>(ent, out var strong))
            strong.Ready = _timing.CurTime + strong.Cooldown;

        _popup.PopupEntity(Loc.GetString(reason, ("user", Identity.Entity(ent, EntityManager))), ent);
    }

    #endregion

    #region Coming down

    private void Release(Entity<WGHeldDoorComponent> door)
    {
        var down = door.Comp.ComesDown;
        RemComp<WGHeldDoorComponent>(door);
        if (down && !TerminatingOrDeleted(door))
            EnsureComp<WGDoorComingDownComponent>(door).Next = _timing.CurTime;
    }

    /// <summary>Shuts a door that was let go of, once nobody is in the way. A bolt or a missing floor leaves it as it is.</summary>
    private void BringDown(Entity<WGDoorComingDownComponent> ent, DoorComponent door)
    {
        if (door.State is DoorState.Closed or DoorState.Welded || !Transform(ent).Anchored || _doors.IsBolted(ent))
        {
            RemComp<WGDoorComingDownComponent>(ent);
            return;
        }

        if (door.State == DoorState.Open && !_doors.GetColliding(ent).Any())
            _doors.TryClose(ent, door);
    }

    private void OnStateChanged(Entity<WGDoorComingDownComponent> ent, ref DoorStateChangedEvent args)
    {
        if (args.State is DoorState.Closed or DoorState.Welded)
            RemCompDeferred<WGDoorComingDownComponent>(ent);
    }

    #endregion
}
