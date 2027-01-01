using Content.Shared._WG.Ghost;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// While <see cref="GhostOrbitDiagnosticsCVars.Enabled"/> is on, logs each way the local ghost's orbit ends: a stop run
/// on this client (with its stack trace), the follow removed by a server state, a move input while orbiting, or the
/// ghost leaving its target without any of those.
/// </summary>
public sealed partial class GhostOrbitDiagnosticsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ILogManager _logs = default!;
    [Dependency] private IPlayerManager _player = default!;

    private ISawmill _sawmill = default!;
    private bool _enabled;

    /// <summary>The target the local ghost was last seen parented to, so a silent drop is reported once.</summary>
    private EntityUid? _watched;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = _logs.GetSawmill("wg.ghost.orbit");
        Subs.CVar(_cfg, GhostOrbitDiagnosticsCVars.Enabled, value => _enabled = value, true);

        SubscribeLocalEvent<StoppedFollowingEntityEvent>(OnStopped);
        SubscribeLocalEvent<FollowerComponent, ComponentRemove>(OnFollowerRemove);
        SubscribeLocalEvent<GhostComponent, MoveInputEvent>(OnGhostMove);
    }

    private void OnStopped(StoppedFollowingEntityEvent ev)
    {
        if (_enabled && ev.Follower == _player.LocalEntity)
            Report(ev.Follower, $"stopped following {ToPrettyString(ev.Following)} on this client", trace: true);
    }

    private void OnFollowerRemove(EntityUid uid, FollowerComponent component, ComponentRemove args)
    {
        if (!_enabled || uid != _player.LocalEntity)
            return;

        // A removal while a state applies came from the server; one outside it is this client's own stop, traced next.
        var source = _timing.ApplyingState ? "by a server state" : "on this client";
        Report(uid, $"follow of {ToPrettyString(component.Following)} removed {source}", trace: false);
    }

    private void OnGhostMove(EntityUid uid, GhostComponent component, ref MoveInputEvent args)
    {
        if (!_enabled || uid != _player.LocalEntity || !HasComp<FollowerComponent>(uid))
            return;

        Report(uid, $"move input while orbiting: {args.OldMovement} -> {args.Entity.Comp.HeldMoveButtons}, directional {args.HasDirectionalMovement}", trace: true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_enabled || _player.LocalEntity is not { } ghost || !TryComp<FollowerComponent>(ghost, out var follower))
        {
            _watched = null;
            return;
        }

        var parent = Transform(ghost).ParentUid;
        if (parent == follower.Following)
        {
            _watched = parent;
            return;
        }

        // Still following, but no longer riding the target: something moved the ghost without ending the follow.
        if (_watched == follower.Following)
            Report(ghost, $"left {ToPrettyString(follower.Following)} while still following it", trace: false);

        _watched = null;
    }

    private void Report(EntityUid ghost, string what, bool trace)
    {
        var xform = Transform(ghost);
        var held = CompOrNull<InputMoverComponent>(ghost)?.HeldMoveButtons;
        var line = $"{what}. Tick {_timing.CurTick}, applying state {_timing.ApplyingState}, in prediction {_timing.InPrediction}, " +
                   $"first predicted {_timing.IsFirstTimePredicted}, held {held}, parent {ToPrettyString(xform.ParentUid)}.";

        if (trace)
            line += Environment.NewLine + Environment.StackTrace;

        _sawmill.Warning(line);
    }
}
