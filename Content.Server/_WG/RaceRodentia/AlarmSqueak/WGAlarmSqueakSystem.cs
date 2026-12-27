using System.Numerics;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.FarCall;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared._WG.RaceRodentia.AlarmSqueak;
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

namespace Content.Server._WG.RaceRodentia.AlarmSqueak;

/// <summary>What a listener makes of an alarm squeak.</summary>
public enum WGSqueakHeard : byte
{
    No,
    Sound,
    Meaning,
}

/// <summary>
/// The alarm squeak: at once, short of reach, heard by friend and foe. Whoever understands the language learns that it
/// means danger and sees where it came from; to anyone else it is a squeak. It is carried by the FarCall module's rules
/// for air, and never says who or what is there.
/// </summary>
public sealed partial class WGAlarmSqueakSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private LanguageSystem _languages = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGFarCallSystem _calls = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAlarmSqueakComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGAlarmSqueakComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGAlarmSqueakComponent, WGAlarmSqueakActionEvent>(OnAction);
    }

    private void OnMapInit(Entity<WGAlarmSqueakComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGAlarmSqueakComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGAlarmSqueakComponent> ent, ref WGAlarmSqueakActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TrySqueak(ent);
    }

    /// <summary>Squeaks, or tells the Rodentia why it can't.</summary>
    public bool TrySqueak(Entity<WGAlarmSqueakComponent> ent)
    {
        if (!_calls.CanCall(ent))
            return false;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} squeaked an alarm");

        var spot = GetNetCoordinates(SpotOf(ent));
        var players = EntityQueryEnumerator<ActorComponent>();
        while (players.MoveNext(out var uid, out var actor))
        {
            var session = actor.PlayerSession;
            if (uid == ent.Owner)
            {
                Play(ent, uid, session, null);
                Tell(uid, session, Loc.GetString("wg-rodentia-squeak-self"));
                continue;
            }

            var heard = Hears(ent, uid);
            if (heard == WGSqueakHeard.No)
                continue;

            var way = _calls.WayTo(uid, ent);
            Play(ent, uid, session, way);
            Tell(uid, session, Loc.GetString(heard == WGSqueakHeard.Meaning ? "wg-rodentia-squeak-danger" : "wg-rodentia-squeak-heard",
                ("where", Where(way))));
            if (heard == WGSqueakHeard.Meaning)
                RaiseNetworkEvent(new WGAlarmArrowEvent(spot, ent.Comp.ArrowTime), session);
        }

        return true;
    }

    /// <summary>What someone would make of a squeak now. Walls don't stop it, and space does.</summary>
    public WGSqueakHeard Hears(Entity<WGAlarmSqueakComponent> ent, EntityUid listener)
    {
        if (HasComp<GhostComponent>(listener) || HasComp<DeafComponent>(listener) || HasComp<SleepingComponent>(listener)
            || _mobState.IsIncapacitated(listener) || _calls.Reach(ent, listener, ent.Comp.Range, 0f) == null)
            return WGSqueakHeard.No;

        return _languages.CanUnderstand(listener, ent.Comp.Language) ? WGSqueakHeard.Meaning : WGSqueakHeard.Sound;
    }

    /// <summary>The middle of the tile a body is on.</summary>
    private EntityCoordinates SpotOf(EntityUid uid)
    {
        var spot = _transform.GetMoverCoordinates(uid);
        return new EntityCoordinates(spot.EntityId, new Vector2(MathF.Floor(spot.X) + 0.5f, MathF.Floor(spot.Y) + 0.5f));
    }

    private void Play(Entity<WGAlarmSqueakComponent> ent, EntityUid listener, ICommonSession session, Direction? way)
    {
        var ear = _transform.GetMapCoordinates(listener);
        _audio.PlayStatic(ent.Comp.Sound, session,
            _transform.ToCoordinates(new MapCoordinates(ear.Position + _calls.SoundOffset(listener, way), ear.MapId)));
    }

    private string Where(Direction? way)
    {
        return way is { } side
            ? Loc.GetString("wg-rodentia-squeak-where", ("direction", ContentLocalizationManager.FormatDirection(side).ToLowerInvariant()))
            : Loc.GetString("wg-rodentia-squeak-where-here");
    }

    private void Tell(EntityUid uid, ICommonSession session, string message)
    {
        _popup.PopupEntity(message, uid, uid, PopupType.MediumCaution);
        _chat.ChatMessageToOne(ChatChannel.Emotes, message, FormattedMessage.EscapeText(message), EntityUid.Invalid, false, session.Channel);
    }
}
