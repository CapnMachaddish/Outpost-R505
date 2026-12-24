using System.Linq;
using System.Numerics;
using Content.Server._WG.RaceOni.OpenHands;
using Content.Server.Administration.Logs;
using Content.Shared._WG.RaceOni.Kata;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.Kata;

/// <summary>What the last step of each kata does. None of them hurts.</summary>
public sealed partial class WGKataMovesSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGKataSystem _kata = default!;
    [Dependency] private WGPersonMoveSystem _move = default!;

    private static readonly SoundSpecifier Whoosh = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(3f));

    /// <summary>How long a locker holds whoever was put away before they can push it open.</summary>
    private static readonly TimeSpan ShutFor = TimeSpan.FromSeconds(1);

    /// <summary>What each press of a movement key takes off the time on the wall.</summary>
    private static readonly TimeSpan Wriggle = TimeSpan.FromSeconds(0.25);

    /// <summary>How far from a wall someone hangs, and how far off it they are down again, in tiles.</summary>
    private const float WallGap = 0.35f;
    private const float Loose = 0.5f;

    /// <summary>Kata waiting for the blow that ended them to finish.</summary>
    private readonly List<(EntityUid User, WGKataKind Kind, EntityUid? Target)> _waiting = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGKataComponent, WGKataFinishedEvent>(OnFinished);
        SubscribeLocalEvent<WGKataCaughtComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGHungUpComponent, MoveInputEvent>(OnWriggle);
        SubscribeLocalEvent<WGHungUpComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGHungUpComponent, RejuvenateEvent>(OnHungRejuvenate);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var (user, kind, target) in _waiting.ToArray())
        {
            if (!TerminatingOrDeleted(user) && TryComp<WGKataComponent>(user, out var kata))
                Do((user, kata), kind, target);
        }

        _waiting.Clear();
        var hung = EntityQueryEnumerator<WGHungUpComponent>();
        while (hung.MoveNext(out var uid, out var comp))
        {
            if (_timing.CurTime < comp.Until && !_mobState.IsIncapacitated(uid) && IsAt(uid, comp.Spot))
                continue;

            RemComp<WGHungUpComponent>(uid);
            _popup.PopupEntity(Loc.GetString("wg-oni-kata-down", ("target", Identity.Entity(uid, EntityManager))), uid);
        }
    }

    private void OnFinished(Entity<WGKataComponent> ent, ref WGKataFinishedEvent args)
    {
        _waiting.Add((ent, args.Kind, args.Target));
    }

    private void Do(Entity<WGKataComponent> ent, WGKataKind kind, EntityUid? target)
    {
        if (kind == WGKataKind.Sweep)
        {
            Sweep(ent);
            return;
        }

        if (target is not { } one || TerminatingOrDeleted(one))
            return;

        if (TryComp<PullableComponent>(one, out var pullable) && pullable.Puller != null)
            _pulling.TryStopPull(one, pullable);

        var done = kind switch
        {
            WGKataKind.PutAway => PutAway(ent, one),
            WGKataKind.ChangePlaces => ChangePlaces(ent, one),
            _ => HangUp(ent, one),
        };
        if (!done)
            return;

        _move.Spare(one, ent);
        _audio.PlayPvs(Whoosh, ent);
        _adminLog.Add(LogType.Throw, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} ended the kata {kind} on {ToPrettyString(one):target}");
    }

    private void Tell(Entity<WGKataComponent> ent, string key, EntityUid target)
    {
        _popup.PopupEntity(Loc.GetString(key, ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(target, EntityManager))),
            ent, PopupType.MediumCaution);
    }

    /// <summary>Into the open locker behind them, and shut. It isn't locked.</summary>
    private bool PutAway(Entity<WGKataComponent> ent, EntityUid target)
    {
        if (_kata.LockerBehind(ent, target) is not { } locker)
            return false;

        SharedEntityStorageComponent? storage = null;
        if (!_storage.ResolveStorage(locker, ref storage))
            return false;

        var before = Transform(target).Coordinates;
        _transform.SetCoordinates(target, new EntityCoordinates(locker, storage.EnteringOffset));
        _transform.AttachToGridOrMap(target);
        _storage.CloseStorage(locker, storage);
        if (!_containers.IsEntityInContainer(target))
        {
            // Too big for it. They are only beside it now.
            _storage.OpenStorage(locker, storage);
            _transform.SetCoordinates(target, before);
            return false;
        }

        storage.NextInternalOpenAttempt = _timing.CurTime + ShutFor;
        Dirty(locker, storage);
        Tell(ent, "wg-oni-kata-put-away", target);
        return true;
    }

    private bool ChangePlaces(Entity<WGKataComponent> ent, EntityUid target)
    {
        var here = _transform.GetMapCoordinates(ent);
        var there = _transform.GetMapCoordinates(target);
        if (here.MapId != there.MapId || !_move.IsClear(target, there, here) || !_move.IsClear(ent, here, there))
            return false;

        _transform.SetMapCoordinates(ent, there);
        _transform.SetMapCoordinates(target, here);
        Tell(ent, "wg-oni-kata-change-places", target);
        return true;
    }

    /// <summary>Up on the wall behind them by the collar, hands free.</summary>
    private bool HangUp(Entity<WGKataComponent> ent, EntityUid target)
    {
        if (_kata.WallBehind(ent, target) is not { } distance)
            return false;

        var there = _transform.GetMapCoordinates(target);
        var way = Vector2.Normalize(there.Position - _transform.GetWorldPosition(ent));
        var spot = new MapCoordinates(there.Position + way * MathF.Max(distance - WallGap, 0f), there.MapId);
        _transform.SetMapCoordinates(target, spot);
        var hung = EnsureComp<WGHungUpComponent>(target);
        hung.Until = _timing.CurTime + ent.Comp.HangTime;
        hung.Spot = _transform.GetMoverCoordinates(target);
        Tell(ent, "wg-oni-kata-hang-up", target);
        return true;
    }

    private void Sweep(Entity<WGKataComponent> ent)
    {
        foreach (var other in _kata.Swept(ent).ToArray())
        {
            if (!_stun.TryKnockdown(other, ent.Comp.SweepTime, true))
                continue;

            _kata.Catch(other, WGKataKind.Sweep, ent.Comp.Mercy);
            _move.Tell(other, ent);
        }

        _audio.PlayPvs(Whoosh, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-kata-sweep", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.MediumCaution);
    }

    #region On the wall

    private bool IsAt(EntityUid uid, EntityCoordinates spot)
    {
        if (!spot.IsValid(EntityManager))
            return false;

        var here = _transform.GetMapCoordinates(uid);
        var there = _transform.ToMapCoordinates(spot);
        return here.MapId == there.MapId && (here.Position - there.Position).Length() <= Loose;
    }

    private void OnWriggle(Entity<WGHungUpComponent> ent, ref MoveInputEvent args)
    {
        // Every fresh press counts, holding a key doesn't.
        if (args.HasDirectionalMovement && args.Entity.Comp.HeldMoveButtons != args.OldMovement)
            ent.Comp.Until -= Wriggle;
    }

    private void OnExamined(Entity<WGHungUpComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-oni-kata-examine-hung", ("target", Identity.Entity(ent, EntityManager))));
    }

    private void OnHungRejuvenate(Entity<WGHungUpComponent> ent, ref RejuvenateEvent args)
    {
        RemComp<WGHungUpComponent>(ent);
    }

    private void OnRejuvenate(Entity<WGKataCaughtComponent> ent, ref RejuvenateEvent args)
    {
        RemComp<WGKataCaughtComponent>(ent);
    }

    #endregion
}
