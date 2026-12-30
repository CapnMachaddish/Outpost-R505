using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Administration.Managers;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.Doors.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Electrocution;
using Content.Shared.Intellicard;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;
using System.Diagnostics.CodeAnalysis;
using Content.Shared._CorvaxNext.Silicons.Borgs;
using Content.Shared._WG.Performance; // WOLFGATE(Performance)
using Content.Shared._WG.Cyborgs; // WOLFGATE(Cyborgs)

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem : EntitySystem
{
    [Dependency] private   ISharedAdminManager _admin = default!;
    [Dependency] private   IGameTiming _timing = default!;
    [Dependency] private   INetManager _net = default!;
    [Dependency] private   ItemSlotsSystem _slots = default!;
    [Dependency] private   ItemToggleSystem _toggles = default!;
    [Dependency] private   ActionBlockerSystem _blocker = default!;
    [Dependency] private   MetaDataSystem _metadata = default!;
    [Dependency] private   SharedAirlockSystem _airlocks = default!;
    [Dependency] private   SharedAppearanceSystem _appearance = default!;
    [Dependency] private   SharedAudioSystem _audio = default!;
    [Dependency] private   SharedContainerSystem _containers = default!;
    [Dependency] private   SharedDoorSystem _doors = default!;
    [Dependency] private   SharedDoAfterSystem _doAfter = default!;
    [Dependency] private   SharedElectrocutionSystem _electrify = default!;
    [Dependency] private   SharedEyeSystem _eye = default!;
    [Dependency] protected SharedMapSystem Maps = default!;
    [Dependency] private   SharedMindSystem _mind = default!;
    [Dependency] private   SharedMoverController _mover = default!;
    [Dependency] private   SharedPopupSystem _popup = default!;
    [Dependency] private   SharedPowerReceiverSystem PowerReceiver = default!;
    [Dependency] private   SharedTransformSystem _xforms = default!;
    [Dependency] private   SharedUserInterfaceSystem _uiSystem = default!;
    [Dependency] private   StationAiVisionSystem _vision = default!;

    [Dependency] private SharedAiRemoteControlSystem _remoteSystem = default!; // Corvax-Next-AiRemoteControl

    // StationAiHeld is added to anything inside of an AI core.
    // StationAiHolder indicates it can hold an AI positronic brain (e.g. holocard / core).
    // StationAiCore holds functionality related to the core itself.
    // StationAiWhitelist is a general whitelist to stop it being able to interact with anything
    // StationAiOverlay handles the static overlay. It also handles interaction blocking on client and server
    // for anything under it.

    private EntityQuery<BroadphaseComponent> _broadphaseQuery;
    private EntityQuery<MapGridComponent> _gridQuery;

    private static readonly EntProtoId DefaultAi = "StationAiBrain";

    private const float MaxVisionMultiplier = 5f;

    /// <summary>
    /// Mono: Rate limit for "device not responding" popup messages in seconds.
    /// </summary>
    private const float DeviceNotRespondingCooldown = 1.5f;

    /// <summary>
    /// Mono: Tracks the last time a "device not responding" popup was shown for each entity.
    /// </summary>
    private readonly Dictionary<EntityUid, TimeSpan> _lastDeviceNotRespondingPopup = new();

    public override void Initialize()
    {
        base.Initialize();

        _broadphaseQuery = GetEntityQuery<BroadphaseComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();

        InitializeAirlock();
        InitializeHeld();
        InitializeLight();

        SubscribeLocalEvent<StationAiWhitelistComponent, BoundUserInterfaceCheckRangeEvent>(OnAiBuiCheck);

        SubscribeLocalEvent<StationAiOverlayComponent, AccessibleOverrideEvent>(OnAiAccessible);
        SubscribeLocalEvent<StationAiOverlayComponent, InRangeOverrideEvent>(OnAiInRange);
        SubscribeLocalEvent<StationAiOverlayComponent, MenuVisibilityEvent>(OnAiMenu);

        SubscribeLocalEvent<StationAiHolderComponent, ComponentInit>(OnHolderInit);
        SubscribeLocalEvent<StationAiHolderComponent, ComponentRemove>(OnHolderRemove);
        SubscribeLocalEvent<StationAiHolderComponent, AfterInteractEvent>(OnHolderInteract);
        SubscribeLocalEvent<StationAiHolderComponent, MapInitEvent>(OnHolderMapInit);
        SubscribeLocalEvent<StationAiHolderComponent, EntInsertedIntoContainerMessage>(OnHolderConInsert);
        SubscribeLocalEvent<StationAiHolderComponent, EntRemovedFromContainerMessage>(OnHolderConRemove);
        SubscribeLocalEvent<StationAiHolderComponent, IntellicardDoAfterEvent>(OnIntellicardDoAfter);

        SubscribeLocalEvent<StationAiCoreComponent, EntInsertedIntoContainerMessage>(OnAiInsert);
        SubscribeLocalEvent<StationAiCoreComponent, EntRemovedFromContainerMessage>(OnAiRemove);
        SubscribeLocalEvent<StationAiCoreComponent, MapInitEvent>(OnAiMapInit);
        SubscribeLocalEvent<StationAiCoreComponent, ComponentShutdown>(OnAiShutdown);
        SubscribeLocalEvent<StationAiCoreComponent, PowerChangedEvent>(OnCorePower);
        SubscribeLocalEvent<StationAiCoreComponent, GetVerbsEvent<Verb>>(OnCoreVerbs);
    }

    private void OnCoreVerbs(Entity<StationAiCoreComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!_admin.IsAdmin(args.User) ||
            TryGetHeld((ent.Owner, ent.Comp), out _))
        {
            return;
        }

        var user = args.User;

        args.Verbs.Add(new Verb()
        {
            Text = Loc.GetString("station-ai-takeover"),
            Category = VerbCategory.Debug,
            Act = () =>
            {
                var brain = SpawnInContainerOrDrop(DefaultAi, ent.Owner, StationAiCoreComponent.Container);
                _mind.ControlMob(user, brain);
            },
            Impact = LogImpact.High,
        });
    }

    private void OnAiAccessible(Entity<StationAiOverlayComponent> ent, ref AccessibleOverrideEvent args)
    {
        args.Handled = true;

        // Hopefully AI never needs storage
        if (_containers.TryGetContainingContainer(args.Target, out var targetContainer))
        {
            return;
        }

        if (!_containers.IsInSameOrTransparentContainer(args.User, args.Target, otherContainer: targetContainer))
        {
            return;
        }

        args.Accessible = true;
    }

    private void OnAiMenu(Entity<StationAiOverlayComponent> ent, ref MenuVisibilityEvent args)
    {
        args.Visibility &= ~MenuVisibility.NoFov;
    }

    private void OnAiBuiCheck(Entity<StationAiWhitelistComponent> ent, ref BoundUserInterfaceCheckRangeEvent args)
    {
        if (!HasComp<StationAiHeldComponent>(args.Actor))
            return;

        // WOLFGATE(Performance) START: camera vision is worked out only on the tick the player's windows are checked
        // Same tick and period as SharedInteractionSystem.HandleUserInterfaceRangeCheck, which passes the rest.
        if (_net.IsServer && !WGTickSpread.Due(args.Actor.Owner, _timing.CurTick, 5))
        {
            args.Result = BoundUserInterfaceRangeResult.Pass;
            return;
        }
        // WOLFGATE END

        args.Result = BoundUserInterfaceRangeResult.Fail;

        // WOLFGATE(Cyborgs) START: a core that is loose or without power works nothing
        if (WGLooksFromCore(args.Actor.Owner))
            return;
        // WOLFGATE END

        if (WGStationRefuses(args.Actor.Owner, args.Target)) // WOLFGATE(AiStations): another side's station keeps no window open
            return;

        // Similar to the inrange check but more optimised so server doesn't die.
        var targetXform = Transform(args.Target);

        // No cross-grid
        if (targetXform.GridUid != args.Actor.Comp.GridUid)
        {
            return;
        }

        // WOLFGATE(AiSight) START: the window of a machine that reports to its AI stays open without a camera
        if (WGReportsIn(args.Actor, args.Target))
        {
            args.Result = BoundUserInterfaceRangeResult.Pass;
            return;
        }
        // WOLFGATE END

        if (!_broadphaseQuery.TryComp(targetXform.GridUid, out var broadphase) || !_gridQuery.TryComp(targetXform.GridUid, out var grid))
        {
            return;
        }

        var targetTile = Maps.LocalToTile(targetXform.GridUid.Value, grid, targetXform.Coordinates);

        lock (_vision)
        {
            if (_vision.IsAccessible((targetXform.GridUid.Value, broadphase, grid), targetTile, fastPath: true))
            {
                args.Result = BoundUserInterfaceRangeResult.Pass;
            }
        }
    }

    private void OnAiInRange(Entity<StationAiOverlayComponent> ent, ref InRangeOverrideEvent args)
    {
        args.Handled = true;

        // WOLFGATE(AiCoreCell) START: an AI that sleeps or whose core is loose still finds its own core, to leave it
        if (WGIsCoreAround(ent, args.Target))
        {
            args.InRange = true;
            return;
        }
        // WOLFGATE END

        // WOLFGATE(AiStations) START: another side's station keeps its machines out of the AI's reach
        if (WGStationRefuses(args.User, args.Target))
        {
            args.InRange = false;
            return;
        }
        // WOLFGATE END

        var targetXform = Transform(args.Target);

        // WOLFGATE(Cyborgs) START: an AI looking out of its core sees a few tiles round it, on a ship or off
        if (WGLooksFromCore(ent))
        {
            args.InRange = !WGSleeps(ent) && _xforms.InRange(ent.Owner, args.Target, WGNearSight); // WOLFGATE(AiSight): one that sleeps sees nothing
            return;
        }
        // WOLFGATE END

        // No cross-grid
        if (targetXform.GridUid != Transform(args.User).GridUid)
        {
            return;
        }

        // Validate it's in camera range yes this is expensive.
        // Yes it needs optimising
        if (!_broadphaseQuery.TryComp(targetXform.GridUid, out var broadphase) || !_gridQuery.TryComp(targetXform.GridUid, out var grid))
        {
            return;
        }

        var targetTile = Maps.LocalToTile(targetXform.GridUid.Value, grid, targetXform.Coordinates);

        // WOLFGATE(AiSight): a machine that reports to its AI needs no camera, and asking it costs far less than a look
        // WOLFGATE(Cyborgs): a hologram clicks as far as it sees; WGSees also holds the lock on the vision's one set of buffers
        args.InRange = WGReportsIn(ent, args.Target) || WGSees(ent, (targetXform.GridUid.Value, broadphase, grid), targetTile);
    }


    private void OnIntellicardDoAfter(Entity<StationAiHolderComponent> ent, ref IntellicardDoAfterEvent args)
    {
        if (args.Cancelled)
            return;

        if (args.Handled)
            return;

        if (!TryComp(args.Args.Target, out StationAiHolderComponent? targetHolder))
            return;

        // Try to insert our thing into them
        if (_slots.CanEject(ent.Owner, args.User, ent.Comp.Slot))
        {
            // Corvax-Next-AiRemoteControl-Start
            if (ent.Comp.Slot.Item != null
                && TryComp<StationAiHeldComponent>(ent.Comp.Slot.Item, out var stationAiHeldComp))
                if (stationAiHeldComp.CurrentConnectedEntity != null)
                    _remoteSystem.ReturnMindIntoAi(stationAiHeldComp.CurrentConnectedEntity.Value);
            // Corvax-Next-AiRemoteControl-End

            if (!_slots.TryInsert(args.Args.Target.Value, targetHolder.Slot, ent.Comp.Slot.Item!.Value, args.User, excludeUserAudio: true))
            {
                return;
            }

            args.Handled = true;
            return;
        }

        // Otherwise try to take from them
        if (_slots.CanEject(args.Args.Target.Value, args.User, targetHolder.Slot))
        {
            if (!_slots.TryInsert(ent.Owner, ent.Comp.Slot, targetHolder.Slot.Item!.Value, args.User, excludeUserAudio: true))
            {
                return;
            }

            args.Handled = true;
        }
    }

    private void OnHolderInteract(Entity<StationAiHolderComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target == null)
            return;

        if (!TryComp(args.Target, out StationAiHolderComponent? targetHolder))
            return;

        //Don't want to download/upload between several intellicards. You can just pick it up at that point.
        if (HasComp<IntellicardComponent>(args.Target))
            return;

        if (!TryComp(args.Used, out IntellicardComponent? intelliComp))
            return;

        var cardHasAi = _slots.CanEject(ent.Owner, args.User, ent.Comp.Slot);
        var coreHasAi = _slots.CanEject(args.Target.Value, args.User, targetHolder.Slot);

        if (cardHasAi && coreHasAi)
        {
            _popup.PopupClient(Loc.GetString("intellicard-core-occupied"), args.User, args.User, PopupType.Medium);
            args.Handled = true;
            return;
        }
        if (!cardHasAi && !coreHasAi)
        {
            _popup.PopupClient(Loc.GetString("intellicard-core-empty"), args.User, args.User, PopupType.Medium);
            args.Handled = true;
            return;
        }

        if (TryGetHeld((args.Target.Value, targetHolder), out var held) && _timing.CurTime > intelliComp.NextWarningAllowed)
        {
            intelliComp.NextWarningAllowed = _timing.CurTime + intelliComp.WarningDelay;
            AnnounceIntellicardUsage(held, intelliComp.WarningSound);
        }

        // Corvax-Next-AiRemoteControl-Start
        if (TryComp<StationAiHeldComponent>(held, out var heldComp))
            if (heldComp.CurrentConnectedEntity != null)
                AnnounceIntellicardUsage(heldComp.CurrentConnectedEntity.Value, intelliComp.WarningSound);
        // Corvax-Next-AiRemoteControl-End

        var doAfterArgs = new DoAfterArgs(EntityManager, args.User, cardHasAi ? intelliComp.UploadTime : intelliComp.DownloadTime, new IntellicardDoAfterEvent(), args.Target, ent.Owner)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
            BreakOnDropItem = true,
            MultiplyDelay = false, // Goobstation
        };

        _doAfter.TryStartDoAfter(doAfterArgs);
        args.Handled = true;
    }

    private void OnHolderInit(Entity<StationAiHolderComponent> ent, ref ComponentInit args)
    {
        _slots.AddItemSlot(ent.Owner, StationAiHolderComponent.Container, ent.Comp.Slot);
    }

    private void OnHolderRemove(Entity<StationAiHolderComponent> ent, ref ComponentRemove args)
    {
        _slots.RemoveItemSlot(ent.Owner, ent.Comp.Slot);
    }

    private void OnHolderConInsert(Entity<StationAiHolderComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        UpdateAppearance((ent.Owner, ent.Comp));
    }

    private void OnHolderConRemove(Entity<StationAiHolderComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        UpdateAppearance((ent.Owner, ent.Comp));
    }

    private void OnHolderMapInit(Entity<StationAiHolderComponent> ent, ref MapInitEvent args)
    {
        UpdateAppearance(ent.Owner);
    }

    private void OnAiShutdown(Entity<StationAiCoreComponent> ent, ref ComponentShutdown args)
    {
        // TODO: Tryqueuedel
        if (_net.IsClient)
            return;

        QueueDel(ent.Comp.RemoteEntity);
        ent.Comp.RemoteEntity = null;
    }

    private void OnCorePower(Entity<StationAiCoreComponent> ent, ref PowerChangedEvent args)
    {
        // TODO: I think in 13 they just straightup die so maybe implement that
        if (args.Powered)
        {
            if (!SetupEye(ent))
                return;

            AttachEye(ent);
        }
        else
        {
            // ClearEye(ent);
            WGLookFromCore(ent); // WOLFGATE(Cyborgs): without an eye the AI looks out of its core, not at a deleted eye
        }
    }

    private void OnAiMapInit(Entity<StationAiCoreComponent> ent, ref MapInitEvent args)
    {
        SetupEye(ent);
        AttachEye(ent);
    }

    public void SwitchRemoteEntityMode(Entity<StationAiCoreComponent?> entity, bool isRemote)
    {
        if (entity.Comp?.Remote == null || entity.Comp.Remote == isRemote)
            return;

        var ent = new Entity<StationAiCoreComponent>(entity.Owner, entity.Comp);

        ent.Comp.Remote = isRemote;

        // WOLFGATE(Cyborgs) START: a hologram deleted with its grid or drone sends the new eye to the core instead of throwing
        // EntityCoordinates? coords = ent.Comp.RemoteEntity != null ? Transform(ent.Comp.RemoteEntity.Value).Coordinates : null;
        EntityCoordinates? coords = ent.Comp.RemoteEntity is { } remote && !TerminatingOrDeleted(remote) ? Transform(remote).Coordinates : null;
        // WOLFGATE END

        // Attach new eye
        ClearEye(ent);

        if (SetupEye(ent, coords))
            AttachEye(ent);

        // Adjust user FoV
        var user = GetInsertedAI(ent);

        if (TryComp<EyeComponent>(user, out var eye))
            _eye.SetDrawFov(user.Value, !isRemote);
    }

    private bool SetupEye(Entity<StationAiCoreComponent> ent, EntityCoordinates? coords = null)
    {
        if (_net.IsClient)
            return false;

        if (ent.Comp.RemoteEntity != null)
            return false;

        if (WGIsLoose(ent)) // WOLFGATE(Cyborgs): a loose core sends no eye out
            return false;

        var proto = ent.Comp.RemoteEntityProto;

        if (coords == null)
            coords = Transform(ent.Owner).Coordinates;

        if (!ent.Comp.Remote)
            proto = ent.Comp.PhysicalEntityProto;

        if (proto != null)
        {
            ent.Comp.RemoteEntity = SpawnAtPosition(proto, coords.Value);
            EnsureComp<WGAiEyeComponent>(ent.Comp.RemoteEntity.Value).Core = ent; // WOLFGATE(Cyborgs): the core hears when its eye is deleted
            Dirty(ent);
        }

        return true;
    }

    private void ClearEye(Entity<StationAiCoreComponent> ent)
    {
        if (_net.IsClient)
            return;

        WGLookAway(ent); // WOLFGATE(Cyborgs): the AI doesn't go on looking through an eye that is deleted
        QueueDel(ent.Comp.RemoteEntity);
        ent.Comp.RemoteEntity = null;
        Dirty(ent);
    }

    private void AttachEye(Entity<StationAiCoreComponent> ent)
    {
        if (ent.Comp.RemoteEntity == null)
            return;

        if (!_containers.TryGetContainer(ent.Owner, StationAiHolderComponent.Container, out var container) ||
            container.ContainedEntities.Count != 1)
        {
            return;
        }

        // Attach them to the portable eye that can move around.
        var user = container.ContainedEntities[0];

        if (TryComp(user, out EyeComponent? eyeComp))
        {
            _eye.SetDrawFov(user, false, eyeComp);
            _eye.SetTarget(user, ent.Comp.RemoteEntity.Value, eyeComp);
            WGSetNearView(user); // WOLFGATE(AiCoreCell): out of a core without an eye, less was sent
        }

        // WOLFGATE(Cyborgs) START: the eye and the hologram go by the AI's name
        if (_net.IsServer)
            _metadata.SetEntityName(ent.Comp.RemoteEntity.Value, MetaData(user).EntityName);
        // WOLFGATE END

        _mover.SetRelay(user, ent.Comp.RemoteEntity.Value);
    }

    private EntityUid? GetInsertedAI(Entity<StationAiCoreComponent> ent)
    {
        if (!_containers.TryGetContainer(ent.Owner, StationAiHolderComponent.Container, out var container) ||
            container.ContainedEntities.Count != 1)
        {
            return null;
        }

        return container.ContainedEntities[0];
    }

    private void OnAiInsert(Entity<StationAiCoreComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != StationAiCoreComponent.Container)
            return;

        if (_timing.ApplyingState)
            return;

        ent.Comp.Remote = true;
        SetupEye(ent);

        // WOLFGATE(Cyborgs) START: put into a core without an eye, the AI looks out of it
        if (ent.Comp.RemoteEntity == null)
            WGLookFromCore(ent);
        // WOLFGATE END

        // Just so text and the likes works properly
        _metadata.SetEntityName(ent.Owner, MetaData(args.Entity).EntityName);

        AttachEye(ent);
    }

    private void OnAiRemove(Entity<StationAiCoreComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != StationAiCoreComponent.Container) // WOLFGATE(AiCoreCell): a cell or a deed card taken out is not the AI leaving
            return;

        if (_timing.ApplyingState)
            return;

        ent.Comp.Remote = true;

        // Reset name to whatever
        _metadata.SetEntityName(ent.Owner, Prototype(ent.Owner)?.Name ?? string.Empty);

        // Remove eye relay
        RemCompDeferred<RelayInputMoverComponent>(args.Entity);

        if (TryComp(args.Entity, out EyeComponent? eyeComp))
        {
            _eye.SetDrawFov(args.Entity, true, eyeComp);
            _eye.SetTarget(args.Entity, null, eyeComp);
        }

        ClearEye(ent);
    }

    private void UpdateAppearance(Entity<StationAiHolderComponent?> entity)
    {
        if (!Resolve(entity.Owner, ref entity.Comp, false))
            return;

        if (!_containers.TryGetContainer(entity.Owner, StationAiHolderComponent.Container, out var container) ||
            container.Count == 0)
        {
            _appearance.SetData(entity.Owner, StationAiVisualState.Key, StationAiState.Empty);
            return;
        }

        _appearance.SetData(entity.Owner, StationAiVisualState.Key, StationAiState.Occupied);
    }

    public virtual void AnnounceIntellicardUsage(EntityUid uid, SoundSpecifier? cue = null) { }

    public virtual bool SetVisionEnabled(Entity<StationAiVisionComponent> entity, bool enabled, bool announce = false)
    {
        if (entity.Comp.Enabled == enabled)
            return false;

        entity.Comp.Enabled = enabled;
        Dirty(entity);

        return true;
    }

    public virtual bool SetWhitelistEnabled(Entity<StationAiWhitelistComponent> entity, bool value, bool announce = false)
    {
        if (entity.Comp.Enabled == value)
            return false;

        entity.Comp.Enabled = value;
        Dirty(entity);

        // WOLFGATE(Cyborgs) START: a cut AI wire also takes away the window an AI has open
        if (!value)
            WGCloseAiWindows(entity);
        // WOLFGATE END

        return true;
    }

    /// <summary>
    /// BUI validation for ai interactions.
    /// </summary>
    private bool ValidateAi(Entity<StationAiHeldComponent?> entity)
    {
        if (!Resolve(entity.Owner, ref entity.Comp, false))
        {
            return false;
        }

        // Check if the AI core can perform complex interactions.
        if (!_blocker.CanComplexInteract(entity.Owner))
        {
            return false;
        }

        // Check if the AI core is anchored.
        if (!TryGetCore(entity.Owner, out var core))
        {
            return false;
        }

        // AI core must be anchored to interact with whitelisted entities.
        var coreTransform = Transform(core.Owner);

        return coreTransform.Anchored;
    }
}

public sealed partial class JumpToCoreEvent : InstantActionEvent
{

}

[Serializable, NetSerializable]
public sealed partial class IntellicardDoAfterEvent : SimpleDoAfterEvent;


[Serializable, NetSerializable]
public enum StationAiVisualState : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum StationAiState : byte
{
    Empty,
    Occupied,
    Dead,
}
