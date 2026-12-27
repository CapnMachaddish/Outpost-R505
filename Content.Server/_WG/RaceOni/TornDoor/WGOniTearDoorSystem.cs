using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.RaceOni.HoldDoor;
using Content.Server._WG.StationProtection;
using Content.Server.Administration.Logs;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RaceOni.HoldDoor;
using Content.Shared._WG.RaceOni.TornDoor;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.TornDoor;

/// <summary>
/// Tears the door out of a dead airlock and puts it back. The airlock itself never leaves: it stays anchored with its
/// name, its access and its wires, and only stands open. So nothing about the ship it belongs to changes, there is never a
/// second airlock, and putting the door back makes it what it was.
/// </summary>
public sealed partial class WGOniTearDoorSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGHoldDoorSystem _hold = default!;
    [Dependency] private WGOniBreathSystem _breath = default!;
    [Dependency] private WGOniDoorBearerSystem _bearers = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    /// <summary>The widest door one body can carry, in tiles. A double airlock is two of them.</summary>
    private const float MaxWidth = 1.1f;

    private static readonly SpriteSpecifier TearIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/shield-halved.svg.192dpi.png"));

    private static readonly SpriteSpecifier MendIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/screwdriver-wrench.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniDoorTearerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGOniDoorTearerComponent, WGOniTearDoorDoAfterEvent>(OnTorn);
        SubscribeLocalEvent<WGOniDoorlessComponent, GetVerbsEvent<InteractionVerb>>(OnMendVerbs);
        SubscribeLocalEvent<WGOniDoorlessComponent, InteractUsingEvent>(OnMaterial);
        SubscribeLocalEvent<WGOniDoorlessComponent, WGOniMendDoorDoAfterEvent>(OnMended);
        SubscribeLocalEvent<WGOniDoorlessComponent, ExaminedEvent>(OnExamined);
    }

    #region Tearing it out

    private void OnGetVerbs(Entity<WGOniDoorTearerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var door = args.Target;
        if (!args.CanInteract || !args.CanAccess || !IsAirlock(door))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStart(ent, door),
            Text = Loc.GetString("wg-oni-torn-verb"),
            Message = Loc.GetString("wg-oni-torn-verb-desc"),
            Icon = TearIcon,
        });
    }

    private bool IsAirlock(EntityUid uid)
    {
        return HasComp<AirlockComponent>(uid) && HasComp<DoorComponent>(uid) && !HasComp<WGOniDoorlessComponent>(uid);
    }

    /// <summary>Begins to tear a door out, or says why not. The whole deck hears it.</summary>
    public bool TryStart(Entity<WGOniDoorTearerComponent> ent, EntityUid door)
    {
        if (!CanTear(ent, door, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("door", door)), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.TearTime, new WGOniTearDoorDoAfterEvent(), ent, door)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _audio.PlayPvs(ent.Comp.StrainSound, door);
        _popup.PopupEntity(Loc.GetString("wg-oni-torn-start", ("user", Identity.Entity(ent, EntityManager)), ("door", door)), door, PopupType.LargeCaution);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} began to tear the door out of {ToPrettyString(door):entity} on {ToPrettyString(Transform(door).GridUid)}");
        return true;
    }

    private void OnTorn(Entity<WGOniDoorTearerComponent> ent, ref WGOniTearDoorDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } door)
            return;

        args.Handled = true;
        TryTear(ent, door);
    }

    /// <summary>Tears a door out at once and puts it in the Oni's arms, checking everything again.</summary>
    public bool TryTear(Entity<WGOniDoorTearerComponent> ent, EntityUid door)
    {
        if (!CanTear(ent, door, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("door", door)), ent, ent);
            return false;
        }

        // Both are there: that was checked just now.
        _breath.TrySpend(ent);
        _strength.Strain(ent, ent.Comp.Stamina);

        var torn = SpawnAttachedTo(ent.Comp.Door, _transform.GetMoverCoordinates(ent));
        var comp = EnsureComp<WGOniTornDoorComponent>(torn);
        comp.Frame = door;
        comp.Look = MetaData(door).EntityPrototype?.ID;
        Dirty(torn, comp);
        EnsureComp<WGOniDoorlessComponent>(door).Door = torn;
        // There is nothing left to come down, if someone held it up before.
        RemComp<WGDoorComingDownComponent>(door);
        _doors.StartOpening(door);

        _audio.PlayPvs(ent.Comp.TearSound, door);
        _popup.PopupEntity(Loc.GetString("wg-oni-torn-out", ("user", Identity.Entity(ent, EntityManager)), ("door", door)), ent, PopupType.LargeCaution);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(ent.Owner):player} tore the door out of {ToPrettyString(door):entity} on {ToPrettyString(Transform(door).GridUid)}");

        // Without room in their hands after all, it lies on the floor.
        if (!_bearers.TryTake(ent, (torn, comp)))
            _bearers.Lay(torn, _transform.GetMoverCoordinates(ent), _transform.GetWorldRotation(ent));

        return true;
    }

    /// <summary>Whether an Oni can tear this door out now, and if not, the line that says why.</summary>
    public bool CanTear(Entity<WGOniDoorTearerComponent> ent, EntityUid door, [NotNullWhen(false)] out string? reason)
    {
        if (!_strength.CanBegin(ent, 0f, out reason))
            return false;

        if (_strength.IsHeldByOthers(ent))
            reason = "wg-oni-refuse-busy";
        else if (_breath.Count(ent) < 1)
            reason = "wg-oni-torn-refuse-breath";
        else if (TryComp<StaminaComponent>(ent, out var stamina) && stamina.StaminaDamage + ent.Comp.Stamina >= stamina.CritThreshold)
            reason = "wg-oni-refuse-tired";
        else if (HasComp<PacifiedComponent>(ent) || IsProtected(door))
            reason = "wg-oni-torn-refuse-protected";
        // Power, bolts, welds and whatever else stops a crowbar, and anything shut in the same doorway.
        else if (_hold.Refusal(door, ent) is { } locked)
            reason = locked;
        else if (!IsAirlock(door) || HasComp<WGHeldDoorComponent>(door) || HasComp<DockingComponent>(door) || IsWide(door))
            reason = "wg-oni-torn-refuse-kind";

        return reason == null;
    }

    /// <summary>A station that protects what stands on it, or a door that something protects by itself.</summary>
    private bool IsProtected(EntityUid door)
    {
        return HasComp<GodmodeComponent>(door) || HasComp<NoDeconstructComponent>(door) || HasComp<WGStationProtectedComponent>(door)
               || _strength.IsProtectedHull(Transform(door).GridUid);
    }

    private bool IsWide(EntityUid door)
    {
        var size = _lookup.GetAABBNoContainer(door, default, Angle.Zero).Size;
        return MathF.Max(size.X, size.Y) > MaxWidth;
    }

    #endregion

    #region Putting it back

    private void OnMendVerbs(Entity<WGOniDoorlessComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !IsDoorAtHand(ent, args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Act = () => TryMend(ent, user, null),
            Text = Loc.GetString("wg-oni-torn-verb-mend"),
            Icon = MendIcon,
        });
    }

    private void OnMaterial(Entity<WGOniDoorlessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsEnough(ent, args.Used))
            return;

        args.Handled = TryMend(ent, args.User, args.Used);
    }

    /// <summary>Whether someone carries the door of this frame, or it lies beside it.</summary>
    private bool IsDoorAtHand(Entity<WGOniDoorlessComponent> ent, EntityUid user)
    {
        var door = ent.Comp.Door;
        if (TerminatingOrDeleted(door) || !TryComp<WGOniTornDoorComponent>(door, out var torn) || torn.Frame != ent.Owner)
            return false;

        if (torn.Bearer is { } bearer)
            return bearer == user;

        var here = _transform.GetMapCoordinates(ent);
        var there = _transform.GetMapCoordinates(door);
        return here.MapId == there.MapId && (here.Position - there.Position).Length() <= ent.Comp.Reach
               && _interaction.InRangeUnobstructed(user, door, ent.Comp.Reach + SharedInteractionSystem.InteractionRange);
    }

    private bool IsEnough(Entity<WGOniDoorlessComponent> ent, EntityUid material)
    {
        return TryComp<StackComponent>(material, out var stack) && stack.StackTypeId == ent.Comp.Material.Id && stack.Count >= ent.Comp.Amount;
    }

    /// <summary>Begins to put the old door back, or with steel in hand a new one.</summary>
    public bool TryMend(Entity<WGOniDoorlessComponent> ent, EntityUid user, EntityUid? material)
    {
        if (material is { } sheets ? !IsEnough(ent, sheets) : !IsDoorAtHand(ent, user))
            return false;

        var args = new DoAfterArgs(EntityManager, user, ent.Comp.MendTime, new WGOniMendDoorDoAfterEvent(), ent, ent, material)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            // Someone with the door in their arms has no hand left for anything else.
            NeedHand = material != null,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-oni-torn-mending", ("user", Identity.Entity(user, EntityManager)), ("door", ent.Owner)), ent);
        return true;
    }

    private void OnMended(Entity<WGOniDoorlessComponent> ent, ref WGOniMendDoorDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (args.Used is { } sheets)
        {
            if (!IsEnough(ent, sheets) || !_stack.Use(sheets, ent.Comp.Amount))
                return;
        }
        else if (IsDoorAtHand(ent, args.User))
        {
            _bearers.TakeAway(ent.Comp.Door);
        }
        else
        {
            return;
        }

        // A door that turns up later fits nowhere any more.
        if (TryComp<WGOniTornDoorComponent>(ent.Comp.Door, out var torn))
            torn.Frame = EntityUid.Invalid;

        _audio.PlayPvs(ent.Comp.MendSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-torn-mended", ("door", ent.Owner)), ent);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):player} put a door back into {ToPrettyString(ent.Owner):entity}");
        RemComp<WGOniDoorlessComponent>(ent);
        _doors.TryClose(ent);
    }

    private void OnExamined(Entity<WGOniDoorlessComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-oni-torn-examine", ("count", ent.Comp.Amount)));
    }

    #endregion
}
