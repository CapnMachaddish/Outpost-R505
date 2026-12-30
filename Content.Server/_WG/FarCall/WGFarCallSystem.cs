using Content.Server._WG.PlayerAsk;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._WG.FarCall;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.Stealth;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.Components;
using Content.Shared.Standing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.FarCall;

/// <summary>
/// A call loud enough to carry across a ship or a stretch of ground. Everyone in earshot hears it from the way it came;
/// those with the same call also get the caller's name and can answer, which tells the caller where they are.
/// </summary>
public sealed partial class WGFarCallSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private FoodSystem _food = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How far from a listener the sound is placed, on the side it comes from.</summary>
    private const float SoundDistance = 6f;

    /// <summary>What each distance is called in the text, and the volume it takes off the sound.</summary>
    private static readonly (string Word, float Volume)[] Bands = { ("near", 0f), ("off", -5f), ("far", -10f) };

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFarCallerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGFarCallerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGFarCallerComponent, WGFarCallActionEvent>(OnAction);
        SubscribeLocalEvent<WGFarCallerComponent, WGFarCallDoAfterEvent>(OnReady);
        SubscribeLocalEvent<WGFarCallerComponent, WGAskAcceptedEvent>(OnAnswered);
    }

    private void OnMapInit(Entity<WGFarCallerComponent> ent, ref MapInitEvent args)
    {
        if (_prototypes.TryIndex(ent.Comp.Call, out var call))
            _actions.AddAction(ent, ref ent.Comp.ActionEntity, call.Action);
    }

    private void OnShutdown(Entity<WGFarCallerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    /// <summary>Left unhandled, so that the cooldown starts with the call and not with a breath that was cut short.</summary>
    private void OnAction(Entity<WGFarCallerComponent> ent, ref WGFarCallActionEvent args)
    {
        if (!args.Handled)
            TryStart(ent);
    }

    /// <summary>Draws breath for the call, or tells the caller why not.</summary>
    public bool TryStart(Entity<WGFarCallerComponent> ent)
    {
        if (!_prototypes.TryIndex(ent.Comp.Call, out var call) || !CanCall(ent))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, call.WindUp, new WGFarCallDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = false,
                MultiplyDelay = false,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString(call.Ready, ("user", Identity.Entity(ent, EntityManager))), ent);
        return true;
    }

    private void OnReady(Entity<WGFarCallerComponent> ent, ref WGFarCallDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_prototypes.TryIndex(ent.Comp.Call, out var call) || !CanCall(ent))
            return;

        _actions.StartUseDelay(ent.Comp.ActionEntity);
        Call(ent, call);
    }

    /// <summary>Sends the call out to everyone it reaches.</summary>
    public void Call(Entity<WGFarCallerComponent> ent, WGFarCallPrototype call)
    {
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} made the call {call.ID}");

        var players = EntityQueryEnumerator<ActorComponent>();
        while (players.MoveNext(out var uid, out var actor))
        {
            if (uid == ent.Owner)
            {
                PlayTo(actor.PlayerSession, uid, ent, call, null, 0);
                continue;
            }

            if (!CanHear(uid) || Reach(ent, uid, call) is not { } used)
                continue;

            var way = WayTo(uid, ent);
            var band = Band(used, call);
            PlayTo(actor.PlayerSession, uid, ent, call, way, band);
            var where = Where(way, band);
            Tell(uid, IsKin(uid, ent)
                ? Loc.GetString(call.HeardKin, ("name", NameOf(ent)), ("where", where))
                : Loc.GetString(call.Heard, ("where", where)));
        }

        if (call.AnswerAlert is not { } alert)
            return;

        var kin = EntityQueryEnumerator<WGFarCallerComponent>();
        while (kin.MoveNext(out var uid, out _))
        {
            if (uid != ent.Owner && IsKin(uid, ent) && CanHear(uid) && Reach(ent, uid, call) != null)
                _ask.TryAsk(ent, uid, alert, call.AnswerTime, queue: true);
        }
    }

    private void OnAnswered(Entity<WGFarCallerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (!_prototypes.TryIndex(ent.Comp.Call, out var call) || call.AnswerAlert is not { } alert || args.Alert != alert
            || !CanCall(args.Asked))
            return;

        if (call.Emote is { } emote)
            _chat.TryEmoteWithChat(args.Asked, emote.Id);

        if (!CanHear(ent) || Reach(args.Asked, ent, call) is not { } used)
        {
            _popup.PopupEntity(Loc.GetString("wg-far-call-unheard"), args.Asked, args.Asked);
            return;
        }

        if (call.Answered is { } answered)
            Tell(ent, Loc.GetString(answered, ("name", NameOf(args.Asked)), ("where", Where(WayTo(ent, args.Asked), Band(used, call)))));
    }

    private bool IsKin(EntityUid uid, Entity<WGFarCallerComponent> caller)
    {
        return TryComp<WGFarCallerComponent>(uid, out var other) && other.Call == caller.Comp.Call;
    }

    /// <summary>Whether a body can call out now, telling it why not.</summary>
    public bool CanCall(EntityUid uid)
    {
        if (Refusal(uid) is not { } refusal)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? Refusal(EntityUid uid)
    {
        if (!_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return "wg-far-call-refuse-out";

        if (_standing.IsDown(uid))
            return "wg-far-call-refuse-down";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-far-call-refuse-cuffed";

        if (!_blocker.CanSpeak(uid) || _food.IsMouthBlocked(uid))
            return "wg-far-call-refuse-mouth";

        return HasAir(uid) ? null : "wg-far-call-refuse-air";
    }

    private bool CanHear(EntityUid uid)
    {
        return !HasComp<GhostComponent>(uid) && !HasComp<DeafComponent>(uid) && !HasComp<SleepingComponent>(uid)
               && !_mobState.IsIncapacitated(uid);
    }

    /// <summary>The name a body goes by, which a covered face hides, or nobody's for one under a cloak.</summary>
    private string NameOf(EntityUid uid)
    {
        return _cloaks.IsCloaked(uid) ? Loc.GetString("wg-far-call-someone") : Identity.Name(uid, EntityManager);
    }

    private void Tell(EntityUid uid, string message)
    {
        _popup.PopupEntity(message, uid, uid, PopupType.Medium);
        if (TryComp<ActorComponent>(uid, out var actor))
        {
            _chatManager.ChatMessageToOne(ChatChannel.Emotes, message, FormattedMessage.EscapeText(message), EntityUid.Invalid, false,
                actor.PlayerSession.Channel);
        }
    }

    /// <summary>
    /// Plays the call for one listener. A client can read where a sound is, so it gets no more than the text says: one
    /// of eight sides, always as far away, and one of three volumes.
    /// </summary>
    private void PlayTo(ICommonSession session, EntityUid listener, EntityUid caller, WGFarCallPrototype call, Direction? way, int band)
    {
        if (VoiceOf(caller, call) is not { } voice)
            return;

        var ear = _transform.GetMapCoordinates(listener);
        _audio.PlayStatic(voice.Sound, session, _transform.ToCoordinates(new MapCoordinates(ear.Position + SoundOffset(listener, way), ear.MapId)),
            voice.Params.WithVolume(voice.Params.Volume + call.Volume + Bands[band].Volume));
    }

    private (SoundSpecifier Sound, AudioParams Params)? VoiceOf(EntityUid caller, WGFarCallPrototype call)
    {
        if (call.Emote is { } emote && TryComp<VocalComponent>(caller, out var vocal) && vocal.EmoteSounds is { } sounds
            && sounds.Sounds.TryGetValue(emote.Id, out var own))
            return (own, sounds.GeneralParams ?? own.Params);

        return call.Sound is { } sound ? (sound, sound.Params) : null;
    }
}
