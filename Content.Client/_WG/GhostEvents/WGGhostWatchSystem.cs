using Content.Client._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Ghost;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Timing;

namespace Content.Client._WG.GhostEvents;

/// <summary>
/// The player's side of ghost pings, and the auto-observer: takes the ghost from one live event to the next until the player
/// moves, clicks in the world or orbits something by hand.
/// </summary>
public sealed partial class WGGhostWatchSystem : EntitySystem
{
    [Dependency] private GhostOrbitSystem _orbit = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>How often it asks what is going on: as often as the server looks.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>How long an answer to a ping is waited for before another can be sent.</summary>
    private static readonly TimeSpan Unanswered = TimeSpan.FromSeconds(3);

    private readonly WGGhostWatchPicker _picker = new();
    private TimeSpan _nextAsk;
    private TimeSpan _nextPing;
    private bool _pingWaits;

    /// <summary>What it asked to orbit last, when, and what the ghost orbits until it gets there.</summary>
    private NetEntity _asked;
    private TimeSpan _askedAt;
    private NetEntity _before;

    /// <summary>Whether it is running. It never starts by itself.</summary>
    public bool Active { get; private set; }

    /// <summary>What it is watching and why, or null when it is off.</summary>
    public string? Status { get; private set; }

    /// <summary>Whether a ping would be sent now rather than refused for coming too soon.</summary>
    public bool CanPing => IsGhost() && _timing.RealTime >= _nextPing;

    /// <summary><see cref="Active"/>, <see cref="Status"/> or <see cref="CanPing"/> changed.</summary>
    public event Action? Changed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGhostWatchEventsEvent>(OnEvents);
        SubscribeNetworkEvent<WGGhostPingResultEvent>(OnPingResult);
        _orbit.OrbitedByHand += Stop;
        CommandBinds.Builder
            .Bind(EngineKeyFunctions.Use, new PointerInputCmdHandler(OnClick, outsidePrediction: true))
            .Bind(EngineKeyFunctions.UseSecondary, new PointerInputCmdHandler(OnClick, outsidePrediction: true))
            .Register<WGGhostWatchSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _orbit.OrbitedByHand -= Stop;
        CommandBinds.Unregister<WGGhostWatchSystem>();
    }

    /// <summary>Points the other ghosts to a target; with none, to what this ghost follows or the spot it is at.</summary>
    public void Ping(NetEntity? target)
    {
        if (!CanPing)
            return;

        HoldPing(Unanswered);
        RaiseNetworkEvent(new WGGhostPingRequestEvent(target));
    }

    /// <summary>Starts taking the ghost from event to event.</summary>
    public void Start()
    {
        if (Active || !IsGhost())
            return;

        Active = true;
        Status = Loc.GetString("wg-ghost-watch-waiting");
        _picker.Reset();
        _asked = NetEntity.Invalid;
        _before = _orbit.Watching ? _orbit.Watched : NetEntity.Invalid;
        _nextAsk = TimeSpan.Zero;
        Changed?.Invoke();
    }

    /// <summary>Stops for good; the ghost stays where it is.</summary>
    public void Stop()
    {
        if (!Active)
            return;

        Active = false;
        Status = null;
        Changed?.Invoke();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_pingWaits && _timing.RealTime >= _nextPing)
        {
            _pingWaits = false;
            Changed?.Invoke();
        }

        if (!Active)
            return;

        if (!IsGhost() || Moves() || TakenElsewhere())
        {
            Stop();
            return;
        }

        if (_timing.RealTime < _nextAsk)
            return;

        _nextAsk = _timing.RealTime + Interval;
        RaiseNetworkEvent(new WGGhostWatchRequestEvent());
    }

    private void OnEvents(WGGhostWatchEventsEvent ev)
    {
        if (!Active)
            return;

        CarryOver();

        // Asked a whole round ago and still not there: the server wouldn't have it, or it is gone.
        var now = _timing.RealTime;
        if (_picker.Key != null && _asked.Valid && _orbit.Watched != _asked && now - _askedAt >= Interval * 0.8)
        {
            _picker.Fail(now);
            _asked = NetEntity.Invalid;
        }

        var picked = _picker.Pick(ev.Rows, _cfg.GetCVar(WGGhostWatchCVars.Categories), now);
        Status = picked is { } row ? Describe(row) : Loc.GetString("wg-ghost-watch-waiting");
        // The list may still name the body that what it watches had before.
        if (picked is { } chosen && chosen.Entity != _asked && !SameBody(chosen.Entity, _asked))
        {
            _before = _orbit.Watching ? _orbit.Watched : NetEntity.Invalid;
            _asked = chosen.Entity;
            _askedAt = now;
            _orbit.Orbit(chosen.Entity, byHand: false);
        }

        Changed?.Invoke();
    }

    private static string Reason(WGGhostWatchRow row)
    {
        if (row.Kind == WGLiveEventKind.Ping)
            return "wg-ghost-watch-reason-ping";

        return row.Urgency switch
        {
            WGLiveEventUrgency.Urgent => "wg-ghost-watch-reason-urgent",
            WGLiveEventUrgency.Quiet => "wg-ghost-watch-reason-quiet",
            _ => "wg-ghost-watch-reason-most",
        };
    }

    private string Describe(WGGhostWatchRow row)
    {
        var reason = Loc.GetString(Reason(row));
        return row.Detail is { Length: > 0 } detail
            ? Loc.GetString("wg-ghost-watch-status-detail", ("title", row.Title), ("detail", detail), ("reason", reason))
            : Loc.GetString("wg-ghost-watch-status", ("title", row.Title), ("reason", reason));
    }

    private bool IsGhost()
    {
        return HasComp<GhostComponent>(_player.LocalEntity);
    }

    private bool Moves()
    {
        return TryComp<InputMoverComponent>(_player.LocalEntity, out var mover) && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != 0;
    }

    /// <summary>Whether the ghost orbits something this didn't ask for, such as by a verb.</summary>
    private bool TakenElsewhere()
    {
        if (!_orbit.Watching)
            return false;

        CarryOver();
        if (_orbit.Watched != _asked)
            return _orbit.Watched != _before;

        // Arrived: going back to the last one is the player's doing from here on.
        _before = NetEntity.Invalid;
        return false;
    }

    /// <summary>Takes over the new body when what it goes to, or was at before, changed its body and took the ghost along.</summary>
    private void CarryOver()
    {
        if (!_orbit.Watching)
            return;

        if (SameBody(_asked, _orbit.Watched))
            _asked = _orbit.Watched;
        else if (SameBody(_before, _orbit.Watched))
            _before = _orbit.Watched;
    }

    /// <summary>Whether two entities are bodies of the same target, which the ghost was carried from one to the other with.</summary>
    private bool SameBody(NetEntity one, NetEntity other)
    {
        return one != other
            && TryComp<WGFollowedBodiesComponent>(_player.LocalEntity, out var followed)
            && followed.Bodies.Contains(one)
            && followed.Bodies.Contains(other);
    }

    /// <summary>A click in the world is the player taking over. Never handles it.</summary>
    private bool OnClick(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        Stop();
        return false;
    }

    private void OnPingResult(WGGhostPingResultEvent ev)
    {
        var wait = TimeSpan.FromSeconds(ev.Wait);
        // Another ping may end sooner, so that wait is only told of.
        HoldPing(ev.Result == WGGhostPingResult.TooMany ? Unanswered : wait);
        var text = ev.Result switch
        {
            WGGhostPingResult.Sent => "wg-ghost-ping-sent",
            WGGhostPingResult.TooSoon => "wg-ghost-ping-too-soon",
            WGGhostPingResult.TooMany => "wg-ghost-ping-too-many",
            WGGhostPingResult.Muted => "wg-ghost-ping-muted",
            _ => "wg-ghost-ping-not-allowed",
        };
        _popup.PopupCursor(Loc.GetString(text, ("seconds", (int) MathF.Ceiling(ev.Wait))));
    }

    private void HoldPing(TimeSpan wait)
    {
        _nextPing = _timing.RealTime + wait;
        _pingWaits = true;
        Changed?.Invoke();
    }
}
