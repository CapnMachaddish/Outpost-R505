using System.Numerics;
using Content.Server._WG.FarCall;
using Content.Server._WG.RaceResomi.Fussing;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared._WG.RaceResomi.AlarmCall;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Localizations;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceResomi.AlarmCall;

/// <summary>
/// The alarm call: a shriek and one of eight directions, for friend and foe in earshot. It says where the Resomi is and
/// which way it points, and never what is there. Those of its flock hear it from twice as far. Every mark is sent to the
/// listener alone, so a call shows nobody who else is near. Air, reach and sides are the FarCall module's.
/// </summary>
public sealed partial class WGAlarmCallSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGFarCallSystem _calls = default!;
    [Dependency] private WGFussSystem _fussing = default!;

    /// <summary>How far off the Resomi has to point, in tiles.</summary>
    private const float MinPoint = 0.5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAlarmCallComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGAlarmCallComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGAlarmCallComponent, WGAlarmCallActionEvent>(OnAction);
    }

    private void OnMapInit(Entity<WGAlarmCallComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGAlarmCallComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGAlarmCallComponent> ent, ref WGAlarmCallActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryCall(ent, args.Target);
    }

    /// <summary>Shrieks and points, or tells the Resomi why it can't.</summary>
    public bool TryCall(Entity<WGAlarmCallComponent> ent, EntityCoordinates target)
    {
        if (!_transform.IsValid(target) || PointedAt(ent, target) is not { } side)
        {
            _popup.PopupEntity(Loc.GetString("wg-resomi-call-point"), ent, ent);
            return false;
        }

        if (!_calls.CanCall(ent))
            return false;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} made an alarm call");

        var spot = SpotOf(ent);
        var aim = spot.Offset(side.ToVec());
        var pointed = _transform.ToMapCoordinates(aim).Position - _transform.ToMapCoordinates(spot).Position;
        var mark = new WGAlarmCallHeardEvent(GetNetCoordinates(spot), GetNetCoordinates(aim), ent.Comp.MarkTime);

        var players = EntityQueryEnumerator<ActorComponent>();
        while (players.MoveNext(out var uid, out var actor))
        {
            var session = actor.PlayerSession;
            // A little longer than a tile, as a shorter way than that has no name.
            var ahead = Name(_calls.WayTo(uid, pointed * 2f));
            if (uid == ent.Owner)
            {
                Play(ent, uid, session, null);
                Tell(uid, session, Loc.GetString("wg-resomi-call-self", ("ahead", ahead)));
                continue;
            }

            if (!Hears(ent, uid))
                continue;

            var way = _calls.WayTo(uid, ent);
            Play(ent, uid, session, way);
            Tell(uid, session, way == null
                ? Loc.GetString("wg-resomi-call-heard-here", ("ahead", ahead))
                : Loc.GetString("wg-resomi-call-heard", ("from", Name(way)), ("ahead", ahead)));
            RaiseNetworkEvent(mark, session);
        }

        return true;
    }

    /// <summary>Whether someone would hear a call now. Walls don't stop it, and space does.</summary>
    public bool Hears(Entity<WGAlarmCallComponent> ent, EntityUid listener)
    {
        if (HasComp<GhostComponent>(listener) || HasComp<DeafComponent>(listener) || HasComp<SleepingComponent>(listener)
            || _mobState.IsIncapacitated(listener))
            return false;

        var range = _fussing.IsFlock(ent, listener) ? ent.Comp.FlockRange : ent.Comp.Range;
        return _calls.Reach(ent, listener, range, 0f) != null;
    }

    /// <summary>Which of the eight sides of its own grid the Resomi points to, or null if that isn't clear.</summary>
    public Direction? PointedAt(EntityUid uid, EntityCoordinates target)
    {
        var from = _transform.GetMapCoordinates(uid);
        var to = _transform.ToMapCoordinates(target);
        var offset = to.Position - from.Position;
        if (from.MapId != to.MapId || !float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || offset.Length() < MinPoint)
            return null;

        var parent = _transform.GetWorldRotation(_transform.GetMoverCoordinates(uid).EntityId);
        return (-parent).RotateVec(offset).GetDir();
    }

    /// <summary>The middle of the tile a body is on.</summary>
    private EntityCoordinates SpotOf(EntityUid uid)
    {
        var spot = _transform.GetMoverCoordinates(uid);
        return new EntityCoordinates(spot.EntityId, new Vector2(MathF.Floor(spot.X) + 0.5f, MathF.Floor(spot.Y) + 0.5f));
    }

    private void Play(Entity<WGAlarmCallComponent> ent, EntityUid listener, ICommonSession session, Direction? way)
    {
        var ear = _transform.GetMapCoordinates(listener);
        _audio.PlayStatic(ent.Comp.Sound, session,
            _transform.ToCoordinates(new MapCoordinates(ear.Position + _calls.SoundOffset(listener, way), ear.MapId)));
    }

    private static string Name(Direction? way)
    {
        return way is { } side ? ContentLocalizationManager.FormatDirection(side).ToLowerInvariant() : string.Empty;
    }

    private void Tell(EntityUid uid, ICommonSession session, string message)
    {
        _popup.PopupEntity(message, uid, uid, PopupType.MediumCaution);
        _chat.ChatMessageToOne(ChatChannel.Emotes, message, FormattedMessage.EscapeText(message), EntityUid.Invalid, false, session.Channel);
    }
}
