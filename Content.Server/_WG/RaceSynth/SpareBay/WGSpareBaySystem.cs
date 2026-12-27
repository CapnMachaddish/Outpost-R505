using Content.Server._WG.Synthetics;
using Content.Server.Cargo.Systems;
using Content.Server.Cuffs;
using Content.Server.Power.EntitySystems;
using Content.Server.Silicons.Borgs;
using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.SpareBay;
using Content.Shared._WG.Synthetics;
using Content.Shared.Actions;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSynth.SpareBay;

/// <summary>
/// The spare bay: a cradle in a Synth's or an IPC's spare slot holds one cyborg module, seated and pulled through the open chassis
/// bay. The tools fold out onto extra hands and always go back to their module (WGSpareBaySystem.Tools).
/// </summary>
public sealed partial class WGSpareBaySystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private BorgSystem _borgs = default!;
    [Dependency] private CuffableSystem _cuffs = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGChassisPanelSystem _chassis = default!;
    [Dependency] private WGSpareModuleSystem _modules = default!;
    [Dependency] private WGSynthReadySystem _ready = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSpareCradleComponent, ContainerGettingInsertedAttemptEvent>(OnCradleInsertAttempt);
        SubscribeLocalEvent<WGSpareCradleComponent, WGChassisSeatAttemptEvent>(OnSeatAttempt);
        SubscribeLocalEvent<WGSpareCradleComponent, OrganAddedToBodyEvent>(OnCradleAdded);
        SubscribeLocalEvent<WGSpareCradleComponent, OrganRemovedFromBodyEvent>(OnCradleRemoved);
        SubscribeLocalEvent<WGSpareCradleComponent, EntInsertedIntoContainerMessage>(OnModuleInserted);
        SubscribeLocalEvent<WGSpareCradleComponent, EntRemovedFromContainerMessage>(OnModuleRemoved);
        SubscribeLocalEvent<WGSpareCradleComponent, InteractUsingEvent>(OnCradleInteractUsing, before: new[] { typeof(ItemSlotsSystem) });
        SubscribeLocalEvent<WGSpareCradleComponent, ExaminedEvent>(OnCradleExamined);
        SubscribeLocalEvent<WGSpareToolComponent, PriceCalculationEvent>(OnToolPrice, after: new[] { typeof(BatterySystem) });

        SubscribeLocalEvent<WGSpareBayComponent, ComponentShutdown>(OnBayShutdown);
        SubscribeLocalEvent<WGSpareBayComponent, InteractUsingEvent>(OnBodyInteractUsing, before: new[] { typeof(ItemSlotsSystem) });
        SubscribeLocalEvent<WGSpareBayComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSpareBayComponent, WGSpareSeatDoAfterEvent>(OnSeatDoAfter);
        SubscribeLocalEvent<WGSpareBayComponent, WGSparePullDoAfterEvent>(OnPullDoAfter);
        SubscribeLocalEvent<WGSpareBayComponent, WGChassisPanelBuildEvent>(OnBuildPanel);

        Subs.BuiEvents<WGSpareBayComponent>(WGChassisPanelUiKey.Key, subs =>
        {
            subs.Event<WGSpareToolsMessage>(OnToolsMessage);
            subs.Event<WGSparePullMessage>(OnPullMessage);
        });

        InitializeTools();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ShutdownTools();
    }

    #region Cradle

    /// <summary>A cradle goes in the spare slot of the frame it was made for and in no other body, whoever fits it and however.</summary>
    private void OnCradleInsertAttempt(Entity<WGSpareCradleComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (HasComp<BodyPartComponent>(args.Container.Owner) &&
            !HasComp<WGSynthFrameComponent>(args.Container.Owner))
            args.Cancel();
    }

    private void OnSeatAttempt(Entity<WGSpareCradleComponent> ent, ref WGChassisSeatAttemptEvent args)
    {
        if (!HasComp<WGSynthFrameComponent>(args.Part))
            args.Refusal = "wg-spare-refuse-frame";
    }

    private void OnCradleAdded(Entity<WGSpareCradleComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (!HasComp<WGSynthFrameComponent>(args.Part))
            return;

        var bay = EnsureComp<WGSpareBayComponent>(args.Body);
        bay.Cradle = ent;
        RefreshAction((args.Body, bay));
    }

    private void OnCradleRemoved(Entity<WGSpareCradleComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (TerminatingOrDeleted(args.OldBody) || !TryComp(args.OldBody, out WGSpareBayComponent? bay) || bay.Cradle != ent.Owner)
            return;

        Fold(args.OldBody);
        RemComp(args.OldBody, bay);
    }

    /// <summary>The action goes with the bay, also when a converted body loses it without the cradle being pulled.</summary>
    private void OnBayShutdown(Entity<WGSpareBayComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _actions.RemoveAction(ent, ent.Comp.Action);
        ent.Comp.Action = null;
    }

    private void OnModuleInserted(Entity<WGSpareCradleComponent> ent, ref EntInsertedIntoContainerMessage args) => RefreshBody(ent);

    private void OnModuleRemoved(Entity<WGSpareCradleComponent> ent, ref EntRemovedFromContainerMessage args) => RefreshBody(ent);

    private void RefreshBody(EntityUid cradle)
    {
        if (CompOrNull<OrganComponent>(cradle)?.Body is not { } body || TerminatingOrDeleted(body) ||
            !TryComp(body, out WGSpareBayComponent? bay) || bay.Cradle != cradle)
            return;

        if (GetModule(bay.Cradle) == null)
            Fold(body);

        RefreshAction((body, bay));
    }

    private void RefreshAction(Entity<WGSpareBayComponent> ent)
    {
        if (GetModule(ent.Comp.Cradle) == null)
        {
            _actions.RemoveAction(ent, ent.Comp.Action);
            ent.Comp.Action = null;
        }
        else if (ent.Comp.Action == null && TryComp(ent.Comp.Cradle, out WGSpareCradleComponent? cradle))
        {
            _actions.AddAction(ent, ref ent.Comp.Action, cradle.ActionId);
        }
    }

    /// <summary>The module in a cradle, if it holds one.</summary>
    public EntityUid? GetModule(EntityUid cradle)
    {
        if (!TryComp(cradle, out WGSpareCradleComponent? comp) || !_slots.TryGetSlot(cradle, comp.SlotId, out var slot))
            return null;

        return slot.Item;
    }

    /// <summary>A loose cradle says why it won't take a module; the slot itself only refuses.</summary>
    private void OnCradleInteractUsing(Entity<WGSpareCradleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<BorgModuleComponent>(args.Used) || _modules.Refusal(ent, args.Used) is not { } refusal)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(refusal), ent, args.User);
    }

    private void OnCradleExamined(Entity<WGSpareCradleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(GetModule(ent) is { } module
            ? Loc.GetString("wg-spare-cradle-examine-module", ("module", module))
            : Loc.GetString("wg-spare-cradle-examine-empty"));
    }

    /// <summary>A module sells for what the module is worth. The tools made inside it add nothing.</summary>
    private void OnToolPrice(Entity<WGSpareToolComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    #endregion

    #region Swapping

    private void OnBodyInteractUsing(Entity<WGSpareBayComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<BorgModuleComponent>(args.Used))
            return;

        args.Handled = true;
        TryStartSeat(ent, args.Used, args.User);
    }

    private void OnGetVerbs(Entity<WGSpareBayComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || !BayOpen(ent) ||
            GetModule(ent.Comp.Cradle) is not { } module || !_interaction.WgMayUse(args.User, ent, operate: true))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-chassis-bay-verb-pull", ("item", module)),
            Act = () => TryStartPull(ent, user),
            Priority = -2,
        });
    }

    private bool BayOpen(EntityUid body) => TryComp(body, out WGChassisComponent? chassis) && chassis.BayOpen;

    /// <summary>Starts seating a module in the cradle of an open bay. False, with the reason shown, when it can't go in.</summary>
    public bool TryStartSeat(Entity<WGSpareBayComponent> body, EntityUid module, EntityUid user)
    {
        if (SeatRefusal(body, module) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), body, user);
            return false;
        }

        if (!StartWork(body, user, new WGSpareSeatDoAfterEvent { Cradle = GetNetEntity(body.Comp.Cradle) }, module))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-chassis-bay-installing", ("item", module)), body, user);
        return true;
    }

    private LocId? SeatRefusal(Entity<WGSpareBayComponent> body, EntityUid module)
    {
        if (!BayOpen(body))
            return "wg-chassis-bay-closed-refusal";

        if (!TryComp(body.Comp.Cradle, out WGSpareCradleComponent? cradle))
            return "wg-chassis-bay-no-slot";

        if (GetModule(body.Comp.Cradle) != null)
            return "wg-chassis-bay-slot-full";

        return _modules.Refusal((body.Comp.Cradle, cradle), module);
    }

    /// <summary>Starts pulling the module out of an open bay. False when nothing started.</summary>
    public bool TryStartPull(Entity<WGSpareBayComponent> body, EntityUid user)
    {
        if (GetModule(body.Comp.Cradle) is not { } module)
            return false;

        if (!BayOpen(body))
        {
            _popup.PopupEntity(Loc.GetString("wg-chassis-bay-closed-refusal"), body, user);
            return false;
        }

        var ev = new WGSparePullDoAfterEvent { Cradle = GetNetEntity(body.Comp.Cradle), Module = GetNetEntity(module) };
        if (!StartWork(body, user, ev, null))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-chassis-bay-pulling", ("item", module)), body, user);
        if (user != body.Owner)
        {
            _popup.PopupEntity(Loc.GetString("wg-chassis-bay-pulling-other",
                ("user", Identity.Entity(user, EntityManager)), ("item", module)), body, body, PopupType.MediumCaution);
        }

        return true;
    }

    private bool StartWork(Entity<WGSpareBayComponent> body, EntityUid user, DoAfterEvent ev, EntityUid? used)
    {
        if (!TryComp(body.Comp.Cradle, out WGSpareCradleComponent? cradle))
            return false;

        var time = user == body.Owner ? cradle.WorkTime * cradle.SelfMultiplier : cradle.WorkTime;
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, time, ev, body.Owner, body.Owner, used)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnSeatDoAfter(Entity<WGSpareBayComponent> ent, ref WGSpareSeatDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } module)
            return;

        args.Handled = true;
        if (GetNetEntity(ent.Comp.Cradle) != args.Cradle || SeatRefusal(ent, module) != null || !TryComp(ent.Comp.Cradle, out WGSpareCradleComponent? cradle) ||
            !_slots.TryInsert(ent.Comp.Cradle, cradle.SlotId, module, args.User))
            return;

        _audio.PlayPvs(cradle.SeatSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-chassis-bay-installed", ("item", module)), ent, args.User);
        if (args.User != ent.Owner)
            _popup.PopupEntity(Loc.GetString("wg-chassis-bay-installed-other", ("item", module)), ent, ent);
    }

    private void OnPullDoAfter(Entity<WGSpareBayComponent> ent, ref WGSparePullDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (GetNetEntity(ent.Comp.Cradle) == args.Cradle && GetModule(ent.Comp.Cradle) is { } module && GetNetEntity(module) == args.Module)
            TryPull(ent, args.User);
    }

    /// <summary>Takes the module out of an open bay into the user's hand, or onto the floor. The tools go with it.</summary>
    public bool TryPull(Entity<WGSpareBayComponent> body, EntityUid user)
    {
        if (!BayOpen(body) || !TryComp(body.Comp.Cradle, out WGSpareCradleComponent? cradle))
            return false;

        Fold(body);
        if (!_slots.TryEject(body.Comp.Cradle, cradle.SlotId, user, out var module))
            return false;

        _hands.PickupOrDrop(user, module.Value, dropNear: true);
        _audio.PlayPvs(cradle.SeatSound, body);
        _popup.PopupEntity(Loc.GetString("wg-chassis-bay-pulled", ("item", module.Value)), body, user);
        if (user != body.Owner)
            _popup.PopupEntity(Loc.GetString("wg-chassis-bay-pulled-other", ("item", module.Value)), body, body, PopupType.MediumCaution);

        return true;
    }

    #endregion

    #region Panel

    private void OnToolsMessage(Entity<WGSpareBayComponent> ent, ref WGSpareToolsMessage args)
    {
        // The tools are the Synth's own arms; a mechanic on its panel can only pull the module.
        if (args.Actor != ent.Owner)
            return;

        if (args.Out)
            TryUnfold(ent);
        else
            Fold(ent);
    }

    private void OnPullMessage(Entity<WGSpareBayComponent> ent, ref WGSparePullMessage args) => TryStartPull(ent, args.Actor);

    private void OnBuildPanel(Entity<WGSpareBayComponent> ent, ref WGChassisPanelBuildEvent args)
    {
        var entry = new WGSpareBayEntry
        {
            Out = HasComp<WGSpareToolsOutComponent>(ent),
            Lock = MathF.Max(0f, (float) (ent.Comp.LockedUntil - _timing.CurTime).TotalSeconds),
            DrawRate = CompOrNull<WGSpareCradleComponent>(ent.Comp.Cradle)?.DrawRate ?? 0f,
        };

        if (GetModule(ent.Comp.Cradle) is { } module)
        {
            entry.Module = Name(module);
            entry.CanPull = BayOpen(ent);
            foreach (var tool in ToolNames(module))
                entry.Tools.Add(tool);
        }

        args.Synth.Spare = entry;
    }

    /// <summary>What a module folds out, by name, whether or not it has been made yet.</summary>
    private IEnumerable<string> ToolNames(EntityUid module)
    {
        if (!TryComp(module, out ItemBorgModuleComponent? items))
            yield break;

        var listed = items.Items;
        foreach (var id in listed)
        {
            if (_prototypes.TryIndex<EntityPrototype>(id, out var item) && _modules.IsTool(item))
                yield return item.Name;
        }
    }

    #endregion
}