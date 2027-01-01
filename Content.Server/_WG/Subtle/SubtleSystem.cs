using Content.Server._WG.ChatInput;
using Content.Server._WG.ChatPortraits;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._WG.AdminObserver;
using Content.Shared._WG.ChatLimits;
using Content.Shared._WG.Subtle;
using Robust.Shared.Configuration;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Subtle;

/// <summary>
/// Subtle emotes, after SS13's: a Subtle reaches the players right next to the sender and the ghosts watching, and a
/// AGS reaches only the living, either around the sender, on its tile, or one person it can see.
/// </summary>
/// <remarks>Never recorded to replays; the admin log keeps the text and who received it.</remarks>
public sealed partial class SubtleSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGChatRefusalSystem _refusal = default!;
    [Dependency] private WGChatPortraitSystem _portraits = default!;

    /// <summary>How far a subtle emote carries: the eight tiles around the sender.</summary>
    public const float Range = 1.5f;

    /// <summary>How far away a person named as an AGS's target may be, with a clear view: about a screen.</summary>
    public const float ViewRange = 10f;

    /// <summary>The longest subtle emote a player may send, in characters: the in-character chat limit.</summary>
    public int MaxLength => _cfg.GetCVar(WGChatLimitCVars.IcMaxMessageLength);

    public override void Initialize()
    {
        base.Initialize();

        // Broadcast: the verb goes on any body its player right-clicks, whatever components it has.
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeNetworkEvent<WGSubtleTargetsRequestEvent>(OnTargetsRequest);
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User != args.Target
            || !TryComp<ActorComponent>(args.User, out var actor)
            || !CanSubtle(args.User))
            return;

        var session = actor.PlayerSession;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-subtle-verb"),
            Message = Loc.GetString("wg-subtle-verb-message"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/dot.svg.192dpi.png")),
            // Written in the chat composer, where the reach and the target are picked.
            Act = () => RaiseNetworkEvent(new WGSubtleOpenComposerEvent(), session),
        });
    }

    private void OnTargetsRequest(WGSubtleTargetsRequestEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { Valid: true } source)
            RaiseNetworkEvent(new WGSubtleTargetsEvent(GetTargets(source)), args.SenderSession);
    }

    /// <summary>
    /// Sends <paramref name="message"/> as an emote from <paramref name="source"/> to the players next to it and to
    /// the ghosts who hear the living. A <paramref name="player"/> is held to the chat rate and length limits and must
    /// be controlling the source.
    /// </summary>
    public bool TrySendSubtle(EntityUid source, string message, ICommonSession? player = null)
    {
        if (!TryPrepare(source, ref message, player, out var wrapped))
            return false;

        var recipients = GetRecipients(source);
        AddGhostViewers(source, recipients);
        Deliver(source, message, wrapped, recipients, player, "Subtle emote");
        return true;
    }

    /// <summary>
    /// Sends <paramref name="message"/> as an emote from <paramref name="source"/> that no ghost sees: to the living
    /// around it, on its tile, or to <paramref name="target"/> alone, by <paramref name="reach"/>. A target has to be
    /// alive, player-controlled and in view when the message is sent, or the sender is told it failed.
    /// </summary>
    public bool TrySendAgs(EntityUid source, string message, WGAgsReach reach, EntityUid? target = null, ICommonSession? player = null)
    {
        // Checked before the limits, so a target that walked off doesn't cost the sender's rate budget.
        if (reach == WGAgsReach.Person && (target is not { } person || !CanTarget(source, person)))
        {
            if (player != null)
                _chatManager.DispatchServerMessage(player, Loc.GetString("wg-ags-target-lost"));

            _refusal.Refuse(player);
            return false;
        }

        if (!TryPrepare(source, ref message, player, out var wrapped, ags: true))
            return false;

        var recipients = reach == WGAgsReach.Person
            ? GetSessions(source, target!.Value)
            : GetRecipients(source, reach == WGAgsReach.SameTile, livingOnly: true);
        Deliver(source, message, wrapped, recipients, player, $"AGS emote ({reach})");
        return true;
    }

    /// <summary>
    /// The checks every subtle emote passes, and its text made safe and wrapped for the chat log, in the AGS colour for
    /// <paramref name="ags"/>. A refusal tells the sender's client, which puts the text back.
    /// </summary>
    private bool TryPrepare(EntityUid source, ref string message, ICommonSession? player, out string wrapped, bool ags = false)
    {
        wrapped = string.Empty;
        if (player != null)
        {
            if (player.AttachedEntity != source)
            {
                _refusal.Refuse(player);
                return false;
            }

            // The limits tell the client themselves.
            if (_chatManager.HandleRateLimit(player) != RateLimitStatus.Allowed
                || _chatManager.WgHandleCharRateLimit(player, message.Length) != RateLimitStatus.Allowed
                || _chatManager.MessageCharacterLimit(player, message, MaxLength))
                return false;
        }

        if (!CanSubtle(source))
        {
            _popup.PopupEntity(Loc.GetString("wg-subtle-cannot-emote"), source, source);
            _refusal.Refuse(player);
            return false;
        }

        using var style = _chat.WgBeginStyle(source, ref message, player);
        message = _chat.SanitizeMessageReplaceWords(message.Trim());
        message = FormattedMessage.RemoveMarkupPermissive(message);
        if (string.IsNullOrWhiteSpace(message))
        {
            _refusal.Refuse(player);
            return false;
        }

        // Stripping markup un-escapes it, so what's left is escaped again before emphasis converts.
        // The wrap is italic.
        message = _chat.WgStyledSpeech(source, message, italic: true);

        // Emotes use the identity name, as it doesn't involve the voice.
        var identity = Identity.Entity(source, EntityManager);
        var name = FormattedMessage.EscapeText(Name(identity));
        // The message is escaped with emphasis and colour tags only, so it goes into the wrap as it is.
        wrapped = Loc.GetString(ags ? "wg-ags-wrap-message" : "wg-subtle-wrap-message",
            ("entityName", name),
            ("entity", identity),
            ("message", message));
        message = ChatSystem.WgUnstyled(message);
        return true;
    }

    private void Deliver(EntityUid source, string message, string wrapped, List<ICommonSession> recipients, ICommonSession? player, string kind)
    {
        var names = new List<string>();
        var ownVoice = _chat.WgOwnVoice(source);
        foreach (var recipient in recipients)
        {
            var portrait = ownVoice && recipient.AttachedEntity is { } viewer ? _portraits.Show(source, viewer, recipient) : null;
            _chatManager.ChatMessageToOne(ChatChannel.Subtle, message, wrapped, source, false, recipient.Channel, author: player?.UserId,
                wgPortrait: portrait);

            if (recipient.AttachedEntity is { } listener && listener != source)
                names.Add(ToPrettyString(listener).ToString());
        }

        var heard = names.Count == 0 ? "nobody" : string.Join(", ", names);
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"{kind} from {ToPrettyString(source):user}, seen by {heard}: {message}");
    }

    /// <summary>
    /// The sessions with a body next to <paramref name="source"/>, its own included: on its tile only with
    /// <paramref name="sameTile"/>, and leaving out the dead with <paramref name="livingOnly"/>. Ghosts are never
    /// among them.
    /// </summary>
    public List<ICommonSession> GetRecipients(EntityUid source, bool sameTile = false, bool livingOnly = false)
    {
        var recipients = new List<ICommonSession>();
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { Valid: true } listener)
                continue;

            if (listener == source)
            {
                recipients.Add(session);
                continue;
            }

            if (livingOnly && _mobState.IsDead(listener))
                continue;

            if (sameTile ? OnSameTile(source, listener) && IsBody(listener) : InSubtleRange(source, listener))
                recipients.Add(session);
        }

        return recipients;
    }

    /// <summary>The sessions controlling either entity.</summary>
    private List<ICommonSession> GetSessions(EntityUid source, EntityUid target)
    {
        var recipients = new List<ICommonSession>();
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity == source || session.AttachedEntity == target)
                recipients.Add(session);
        }

        return recipients;
    }

    /// <summary>
    /// Adds the ghosts who hear the living on <paramref name="source"/>'s map, as they see ordinary emotes, unless they
    /// asked not to see Subtle emotes (<see cref="WGSubtleCVars.GhostHideSubtle"/>).
    /// </summary>
    private void AddGhostViewers(EntityUid source, List<ICommonSession> recipients)
    {
        var map = Transform(source).MapID;
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { Valid: true } listener
                || !HasComp<GhostHearingComponent>(listener)
                || HasComp<WGManifestedComponent>(listener)
                || Transform(listener).MapID != map
                || recipients.Contains(session)
                || _netCfg.GetClientCVar(session.Channel, WGSubtleCVars.GhostHideSubtle))
                continue;

            recipients.Add(session);
        }
    }

    /// <summary>
    /// The people <paramref name="source"/> could name as an AGS's target right now, each under the name the source
    /// sees, made unique.
    /// </summary>
    public List<WGSubtleTarget> GetTargets(EntityUid source)
    {
        var targets = new List<WGSubtleTarget>();
        var taken = new HashSet<string>();
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { Valid: true } listener || !CanTarget(source, listener))
                continue;

            var name = WGSubtleTargets.UniqueName(Identity.Name(listener, EntityManager, source), taken);
            taken.Add(name);
            targets.Add(new WGSubtleTarget(GetNetEntity(listener), name));
        }

        return targets;
    }

    /// <summary>
    /// Whether <paramref name="target"/> can be named as an AGS's target by <paramref name="source"/>: someone else,
    /// alive, controlled by a player, not a ghost, and in view.
    /// </summary>
    public bool CanTarget(EntityUid source, EntityUid target)
    {
        return target != source
               && Exists(target)
               && HasComp<ActorComponent>(target)
               && IsBody(target)
               && !_mobState.IsDead(target)
               && _examine.InRangeUnOccluded(source, target, ViewRange);
    }

    /// <summary>Whether <paramref name="listener"/> is a body next to <paramref name="source"/> with nothing blocking its view.</summary>
    public bool InSubtleRange(EntityUid source, EntityUid listener)
    {
        return IsBody(listener) && _examine.InRangeUnOccluded(source, listener, Range);
    }

    /// <summary>Whether both stand on the same tile of the same grid, or of the same map off any grid.</summary>
    public bool OnSameTile(EntityUid source, EntityUid listener)
    {
        var sourceXform = Transform(source);
        var listenerXform = Transform(listener);
        return sourceXform.MapID == listenerXform.MapID
               && sourceXform.GridUid == listenerXform.GridUid
               && _transform.GetGridOrMapTilePosition(source, sourceXform) == _transform.GetGridOrMapTilePosition(listener, listenerXform);
    }

    /// <summary>A manifested admin observer is a ghost that stands among the living, so it counts as they do.</summary>
    private bool IsBody(EntityUid uid)
    {
        return !HasComp<GhostComponent>(uid) || HasComp<WGManifestedComponent>(uid);
    }
}
