using Content.Server._WG.Synthetics;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Actions;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceIpc;

/// <summary>Keeps what an IPC's screen shows: the face its owner picks, and over that what is wrong with the chassis.</summary>
public sealed partial class WGLiveScreenSystem : SharedWGLiveScreenSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private WGChassisPanelSystem _panel = default!;
    [Dependency] private WGIpcReadySystem _ready = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLiveScreenComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGLiveScreenComponent, ComponentShutdown>(OnShutdown);
        SubscribeNetworkEvent<WGPickScreenMessage>(OnPick);
    }

    private void OnMapInit(Entity<WGLiveScreenComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGLiveScreenComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnPick(WGPickScreenMessage msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && TryComp<WGLiveScreenComponent>(uid, out var screen))
            TryPick((uid, screen), msg.Face);
    }

    /// <summary>Puts a face on the screen, or the character's own one back with null.</summary>
    public bool TryPick(Entity<WGLiveScreenComponent> ent, ProtoId<MarkingPrototype>? face)
    {
        if (_ready.Refuses(ent))
            return false;

        if (FindScreen(ent) == null)
        {
            _ready.Tell(ent, "wg-ipc-screen-none");
            return false;
        }

        if (face == ent.Comp.Face || face is { } wanted && !IsPickable(wanted.Id))
            return false;

        if (_timing.CurTime < ent.Comp.NextChange)
        {
            _ready.Tell(ent, "wg-ipc-screen-soon");
            return false;
        }

        ent.Comp.NextChange = _timing.CurTime + ent.Comp.Cooldown;
        ent.Comp.Face = face;
        Dirty(ent);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGLiveScreenComponent>();
        while (query.MoveNext(out var uid, out var screen))
        {
            var fault = FindFault((uid, screen));
            if (fault == screen.Fault)
                continue;

            screen.Fault = fault;
            Dirty(uid, screen);
        }
    }

    private WGScreenFault FindFault(Entity<WGLiveScreenComponent> ent)
    {
        var condition = CompOrNull<WolfmedConsciousnessComponent>(ent)?.Reading.Condition;
        if (_mobState.IsDead(ent) || HasComp<WolfmedShutdownComponent>(ent) || condition == WolfmedCondition.Offline)
            return WGScreenFault.Shutdown;

        if (HasComp<WGChassisRebootComponent>(ent) || condition == WolfmedCondition.Rebooting)
            return WGScreenFault.Reboot;

        if (HasComp<WGLowPowerComponent>(ent)
            || !_panel.TryGetCell(ent, out var cell)
            || cell.Value.Comp.CurrentCharge < cell.Value.Comp.MaxCharge * ent.Comp.LowCharge)
            return WGScreenFault.LowCharge;

        return WGScreenFault.None;
    }
}
