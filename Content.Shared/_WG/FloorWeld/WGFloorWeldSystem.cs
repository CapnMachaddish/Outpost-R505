using Content.Shared.Administration.Logs;
using Content.Shared.Construction.Components;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Rotatable;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Network;

namespace Content.Shared._WG.FloorWeld;

/// <summary>
/// Lets a welder fix anchored machines, belts and thrusters to the floor and cut them loose. Rotating and taking apart are
/// refused on the server, in RotatableSystem and ConstructionSystem.
/// </summary>
public sealed partial class WGFloorWeldSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    private const string WeldingQuality = "Welding";

    /// <summary>Seconds it takes to make or cut a weld.</summary>
    private const float WeldTime = 3f;

    /// <summary>Welding fuel it takes to make or cut a weld.</summary>
    private const float WeldFuel = 3f;

    public override void Initialize()
    {
        base.Initialize();
        // Belts can be rotated but not unwrenched, so both kinds are covered; something that is both answers once.
        SubscribeLocalEvent<AnchorableComponent, GetVerbsEvent<InteractionVerb>>(OnAnchorableVerbs);
        SubscribeLocalEvent<RotatableComponent, GetVerbsEvent<InteractionVerb>>(OnRotatableVerbs);
        SubscribeLocalEvent<AnchorableComponent, WGFloorWeldDoAfterEvent>(OnAnchorableWelded);
        SubscribeLocalEvent<RotatableComponent, WGFloorWeldDoAfterEvent>(OnRotatableWelded);

        SubscribeLocalEvent<WGFloorWeldComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<WGFloorWeldComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<WGFloorWeldComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Whether something can be welded to the floor: anchored, and not a door, locker or vent, which weld shut instead.</summary>
    public bool CanWeld(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.Anchored && xform.GridUid != null
               && !HasComp<WeldableComponent>(uid) && !HasComp<DoorComponent>(uid) && !HasComp<MobStateComponent>(uid);
    }

    private void OnAnchorableVerbs(Entity<AnchorableComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!HasComp<RotatableComponent>(ent))
            AddVerb(ent, args);
    }

    private void OnRotatableVerbs(Entity<RotatableComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        AddVerb(ent, args);
    }

    private void AddVerb(EntityUid uid, GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Using is not { } tool || !_tool.HasQuality(tool, WeldingQuality))
            return;

        var welded = HasComp<WGFloorWeldComponent>(uid);
        if (!welded && !CanWeld(uid))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(welded ? "wg-floor-weld-verb-cut" : "wg-floor-weld-verb"),
            Message = welded ? null : Loc.GetString("wg-floor-weld-verb-message"),
            IconEntity = GetNetEntity(tool),
            Act = () => _tool.UseTool(tool, user, uid, WeldTime, WeldingQuality, new WGFloorWeldDoAfterEvent(!welded), WeldFuel),
        });
    }

    private void OnAnchorableWelded(Entity<AnchorableComponent> ent, ref WGFloorWeldDoAfterEvent args)
    {
        FinishWeld(ent, args);
    }

    private void OnRotatableWelded(Entity<RotatableComponent> ent, ref WGFloorWeldDoAfterEvent args)
    {
        FinishWeld(ent, args);
    }

    private void FinishWeld(EntityUid uid, WGFloorWeldDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Weld == HasComp<WGFloorWeldComponent>(uid) || args.Weld && !CanWeld(uid))
            return;

        args.Handled = true;
        _popup.PopupClient(Loc.GetString(args.Weld ? "wg-floor-weld-done" : "wg-floor-weld-cut"), uid, args.User);
        if (_net.IsClient)
            return;

        if (args.Weld)
            AddComp<WGFloorWeldComponent>(uid);
        else
            RemComp<WGFloorWeldComponent>(uid);

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} {(args.Weld ? "welded" : "cut")} {ToPrettyString(uid):target} {(args.Weld ? "to" : "loose from")} the floor");
    }

    private void OnUnanchorAttempt(Entity<WGFloorWeldComponent> ent, ref UnanchorAttemptEvent args)
    {
        args.Cancel();
        _popup.PopupClient(Loc.GetString("wg-floor-weld-stuck"), ent, args.User);
    }

    /// <summary>Something torn off the floor another way loses its weld; one only moved to a new grid with its floor keeps it.</summary>
    private void OnAnchorChanged(Entity<WGFloorWeldComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (_net.IsClient || args.Anchored || args.Detaching || args.Reanchoring || TerminatingOrDeleted(ent))
            return;

        RemCompDeferred<WGFloorWeldComponent>(ent);
    }

    private void OnExamined(Entity<WGFloorWeldComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-floor-weld-examine"));
    }
}
