using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server._WG.ChatWebhook; // WOLFGATE(ChatWebhook)
using Content.Shared._WG.AdminObserver; // WOLFGATE(AdminObserver)
using Content.Shared._WG.ChatFont; // WOLFGATE(ChatFont)
using Content.Shared._WG.ChatLimits; // WOLFGATE(ChatLimits)
using Content.Server.Chat.Managers;
using Content.Server.Discord.DiscordLink;
using Content.Server.GameTicking;
using Content.Server._EinsteinEngines.Language; // Einstein Engines - Language
using Content.Server.Speech; // Einstein Engines - Language
using Content.Server.Players.RateLimiting;
using Content.Server.Speech.Prototypes;
using Content.Server.Speech.EntitySystems;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared._Starlight.CollectiveMind; // Goobstation - Starlight collective mind port
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared._EinsteinEngines.Language; // Einstein Engines - Language
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Radio;
using Content.Shared.Speech; // WOLFGATE: a voice mask's speech style
using Content.Shared.Station.Components;
using Content.Shared.Whitelist;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Replays;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

// TODO refactor whatever active warzone this class and chatmanager have become
/// <summary>
///     ChatSystem is responsible for in-simulation chat handling, such as whispering, speaking, emoting, etc.
///     ChatSystem depends on ChatManager to actually send the messages.
/// </summary>
public sealed partial class ChatSystem : SharedChatSystem
{
    [Dependency] private IReplayRecordingManager _replay = default!;
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IChatSanitizationManager _sanitizer = default!;
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private StationSystem _stationSystem = default!;
    [Dependency] private MobStateSystem _mobStateSystem = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ReplacementAccentSystem _wordreplacement = default!;
    [Dependency] private EntityWhitelistSystem _whitelistSystem = default!;
    [Dependency] private ExamineSystemShared _examineSystem = default!;
    [Dependency] private DiscordChatLink _discordLink = default!;
    [Dependency] private LanguageSystem _language = default!; // Einstein Engines - Language
    [Dependency] private CollectiveMindUpdateSystem _collectiveMind = default!; // Goobstation - Starlight collective mind port

    public const int VoiceRange = 10; // how far voice goes in world units
    public const int WhisperClearRange = 2; // how far whisper goes while still being understandable, in world units
    public const int WhisperMuffledRange = 5; // how far whisper goes at all, in world units
    public const string DefaultAnnouncementSound = "/Audio/Announcements/announce.ogg";
    public const float DefaultObfuscationFactor = 0.2f; // Percentage of symbols in a whispered message that can be seen even by "far" listeners
    public readonly Color DefaultSpeakColor = Color.White; // Einstein Engines - Language

    private bool _loocEnabled = true;
    private bool _deadLoocEnabled;
    private bool _critLoocEnabled;
    private readonly bool _adminLoocEnabled = true;

    public override void Initialize()
    {
        base.Initialize();
        CacheEmotes();
        Subs.CVar(_configurationManager, CCVars.LoocEnabled, OnLoocEnabledChanged, true);
        Subs.CVar(_configurationManager, CCVars.DeadLoocEnabled, OnDeadLoocEnabledChanged, true);
        Subs.CVar(_configurationManager, CCVars.CritLoocEnabled, OnCritLoocEnabledChanged, true);

        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnGameChange);
    }

    private void OnLoocEnabledChanged(bool val)
    {
        if (_loocEnabled == val) return;

        _loocEnabled = val;
        _chatManager.DispatchServerAnnouncement(
            Loc.GetString(val ? "chat-manager-looc-chat-enabled-message" : "chat-manager-looc-chat-disabled-message"));
    }

    private void OnDeadLoocEnabledChanged(bool val)
    {
        if (_deadLoocEnabled == val) return;

        _deadLoocEnabled = val;
        _chatManager.DispatchServerAnnouncement(
            Loc.GetString(val ? "chat-manager-dead-looc-chat-enabled-message" : "chat-manager-dead-looc-chat-disabled-message"));
    }

    private void OnCritLoocEnabledChanged(bool val)
    {
        if (_critLoocEnabled == val)
            return;

        _critLoocEnabled = val;
        _chatManager.DispatchServerAnnouncement(
            Loc.GetString(val ? "chat-manager-crit-looc-chat-enabled-message" : "chat-manager-crit-looc-chat-disabled-message"));
    }

    private void OnGameChange(GameRunLevelChangedEvent ev)
    {
        switch (ev.New)
        {
            case GameRunLevel.InRound:
                if (!_configurationManager.GetCVar(CCVars.OocEnableDuringRound))
                    _configurationManager.SetCVar(CCVars.OocEnabled, false);
                break;
            case GameRunLevel.PostRound:
            case GameRunLevel.PreRoundLobby:
                if (!_configurationManager.GetCVar(CCVars.OocEnableDuringRound))
                    _configurationManager.SetCVar(CCVars.OocEnabled, true);
                break;
        }
    }

    /// <summary>
    ///     Sends an in-character chat message to relevant clients.
    /// </summary>
    /// <param name="source">The entity that is speaking</param>
    /// <param name="message">The message being spoken or emoted</param>
    /// <param name="desiredType">The chat type</param>
    /// <param name="hideChat">Whether or not this message should appear in the chat window</param>
    /// <param name="hideLog">Whether or not this message should appear in the adminlog window</param>
    /// <param name="shell"></param>
    /// <param name="player">The player doing the speaking</param>
    /// <param name="nameOverride">The name to use for the speaking entity. Usually this should just be modified via <see cref="TransformSpeakerNameEvent"/>. If this is set, the event will not get raised.</param>
    public void TrySendInGameICMessage(
        EntityUid source,
        string message,
        InGameICChatType desiredType,
        bool hideChat, bool hideLog = false,
        IConsoleShell? shell = null,
        ICommonSession? player = null, string? nameOverride = null,
        bool checkRadioPrefix = true,
        bool ignoreActionBlocker = false)
    {
        TrySendInGameICMessage(source, message, desiredType, hideChat ? ChatTransmitRange.HideChat : ChatTransmitRange.Normal, hideLog, shell, player, nameOverride, checkRadioPrefix, ignoreActionBlocker);
    }

    /// <summary>
    ///     Sends an in-character chat message to relevant clients.
    /// </summary>
    /// <param name="source">The entity that is speaking</param>
    /// <param name="message">The message being spoken or emoted</param>
    /// <param name="desiredType">The chat type</param>
    /// <param name="range">Conceptual range of transmission, if it shows in the chat window, if it shows to far-away ghosts or ghosts at all...</param>
    /// <param name="shell"></param>
    /// <param name="player">The player doing the speaking</param>
    /// <param name="nameOverride">The name to use for the speaking entity. Usually this should just be modified via <see cref="TransformSpeakerNameEvent"/>. If this is set, the event will not get raised.</param>
    /// <param name="ignoreActionBlocker">If set to true, action blocker will not be considered for whether an entity can send this message.</param>
    public void TrySendInGameICMessage(
        EntityUid source,
        string message,
        InGameICChatType desiredType,
        ChatTransmitRange range,
        bool hideLog = false,
        IConsoleShell? shell = null,
        ICommonSession? player = null,
        string? nameOverride = null,
        bool checkRadioPrefix = true,
        bool ignoreActionBlocker = false,
        LanguagePrototype? languageOverride = null // Einstein Engines - Language
        )
    {
        message = Content.Server._WG.NanoChat.WGEmojiFilter.Strip(message); // WOLFGATE(NanoChat): emoji are for ColoTalk, OOC and LOOC
        if (HasComp<GhostComponent>(source) && !HasComp<WGManifestedComponent>(source)) // WOLFGATE(AdminObserver): a manifested admin observer speaks in character
        {
            // Ghosts can only send dead chat messages, so we'll forward it to InGame OOC.
            TrySendInGameOOCMessage(source, message, InGameOOCChatType.Dead, range == ChatTransmitRange.HideChat, shell, player);
            return;
        }

        // Goobstation - Starlight collective mind port
        if (TryComp<CollectiveMindComponent>(source, out var collective))
            _collectiveMind.UpdateCollectiveMind(source, collective);

        if (player != null && _chatManager.HandleRateLimit(player) != RateLimitStatus.Allowed)
            return;

        if (player != null && _chatManager.WgHandleCharRateLimit(player, message.Length) != RateLimitStatus.Allowed) // WOLFGATE(ChatLimits): long messages count by size too
            return;

        // Sus
        if (player?.AttachedEntity is { Valid: true } entity && source != entity)
        {
            return;
        }

        if (!CanSendInGame(message, shell, player, _configurationManager.GetCVar(WGChatLimitCVars.IcMaxMessageLength))) // WOLFGATE(ChatLimits): in-character length limit
            return;

        ignoreActionBlocker = CheckIgnoreSpeechBlocker(source, ignoreActionBlocker);

        // this method is a disaster
        // every second i have to spend working with this code is fucking agony
        // scientists have to wonder how any of this was merged
        // coding any game admin feature that involves chat code is pure torture
        // changing even 10 lines of code feels like waterboarding myself
        // and i dont feel like vibe checking 50 code paths
        // so we set this here
        // todo free me from chat code
        if (player != null)
        {
            _chatManager.EnsurePlayer(player.UserId).AddEntity(GetNetEntity(source));
        }

        // WOLFGATE(ChatFormatting) START: typed style tags come off here, and the wraps put the colours back on
        using var wgStyle = WgBeginStyle(source, ref message, player, hideLog);
        if (string.IsNullOrWhiteSpace(message))
        {
            _chatManager.WgRefuse(player); // nothing but emoji or tags: the sender's client puts the text back
            return;
        }

        if (player != null)
            message = WgFoldLines(message.TrimStart(), desiredType);
        // WOLFGATE END

        // WOLFGATE(StaffMentions) START: staff pings; the username stays out of in-character text
        using var wgMentions = EntityManager.System<Content.Server._WG.StaffMentions.WGStaffMentionSystem>().Begin(player, message, true, out message, routed: true);
        if (message.Length == 0)
            return;
        // WOLFGATE END

        if (desiredType == InGameICChatType.Speak && message.StartsWith(LocalPrefix))
        {
            // prevent radios and remove prefix.
            checkRadioPrefix = false;
            message = message[1..];
        }

        var language = languageOverride ?? _language.GetLanguage(source); // Einstein Engines - Language

        bool shouldCapitalize = (desiredType != InGameICChatType.Emote);
        bool shouldPunctuate = _configurationManager.GetCVar(CCVars.ChatPunctuation);
        // Capitalizing the word I only happens in English, so we check language here
        bool shouldCapitalizeTheWordI = (!CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Parent.Name == "en")
            || (CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Name == "en");

        if (desiredType == InGameICChatType.CollectiveMind && WgTrySendQuietCircle(source, message)) // WOLFGATE(RaceSkrell): goes only to the few in a Skrell's circle, before "lol" becomes a laugh everyone sees
            return;

        message = SanitizeInGameICMessage(source, message, out var emoteStr, shouldCapitalize, shouldPunctuate, shouldCapitalizeTheWordI);

        var prefix = _language.GetLanguageFromPrefix(source, ref message, out var parsed, true); // Starlight: Language prefixes
        language = parsed && _language.CanSpeak(source, prefix) ? prefix : language;

        // Was there an emote in the message? If so, send it.
        if (player != null && emoteStr != message && emoteStr != null)
        {
            using var wgPlain = WgNoStyle(source); // WOLFGATE(ChatFormatting): the colours belong to the words, not the emote
            SendEntityEmote(source, emoteStr, range, nameOverride, language, ignoreActionBlocker); // Einstein Engines - Language
        }

        // This can happen if the entire string is sanitized out.
        if (string.IsNullOrEmpty(message))
            return;

        // This is really terrible. I hate myself for doing this. [-] Einstein Engines - Languages
        if (language.SpeechOverride.ChatTypeOverride is { } chatTypeOverride)
            desiredType = chatTypeOverride;
        // Mono Change: Is this being sent direct
        var targetEv = new CheckTargetedSpeechEvent();
        RaiseLocalEvent(source, targetEv);
        if (targetEv.WgSilenced) // WOLFGATE(RaceDiona): a hushed mind isn't heard inside the head or out of it
            return;

        if (targetEv.Targets.Count > 0 && !targetEv.ChatTypeIgnore.Contains(desiredType))
        {
            SendEntityDirect(source, message, range, nameOverride, targetEv.Targets, language);
            return;
        }

        // WOLFGATE(Chimera) START: hivemind text from the channel selector has no + prefix, so it goes to the default mind
        if (desiredType == InGameICChatType.CollectiveMind && !message.StartsWith(CollectiveMindPrefix))
            message = $"{CollectiveMindPrefix} {message}";
        // WOLFGATE END

        // WOLFGATE(Xenonids): a xeno's radio prefix sends the message to its hive instead
        if (checkRadioPrefix && EntityManager.System<Content.Server._WG.Xenonids.Hive.XenoHiveChatSystem>().TrySendHiveMessage(source, WgHiveText(source, message))) // WOLFGATE(ChatFormatting): hive chat shows typed tags as text
            return;

        // This message may have a radio prefix, and should then be whispered to the resolved radio channel
        if (checkRadioPrefix)
        {
            if (TryProccessRadioMessage(source, message, out var modMessage, out var channel))
            {
                SendEntityWhisper(source, WgOneLine(modMessage), range, channel, nameOverride, language, hideLog, ignoreActionBlocker); // Einstein Engines - Language // WOLFGATE(ChatFormatting): a radio line is one line
                return;
            }
        }

        // Goobstation - Starlight collective mind port
        if (desiredType == InGameICChatType.CollectiveMind)
        {
            if (TryProccessCollectiveMindMessage(source, message, out var modMessage, out var channel))
            {
                SendCollectiveMindChat(source, modMessage, channel);
                return;
            }
        }

        if (desiredType == InGameICChatType.Speak && WgSpeechMuffledByVacuum(source, language)) // WOLFGATE(Speech): thin air only carries a whisper
            desiredType = InGameICChatType.Whisper; // WOLFGATE(Speech)
        if (desiredType == InGameICChatType.Speak && WgVoiceIsQuiet(source, language)) // WOLFGATE(Speech): a speaker who can only whisper, such as a Vox with its throat shut
            desiredType = InGameICChatType.Whisper; // WOLFGATE(Speech)
        // Otherwise, send whatever type.
        switch (desiredType)
        {
            case InGameICChatType.Speak:
                SendEntitySpeak(source, message, range, nameOverride, language, hideLog, ignoreActionBlocker); // Einstein Engines - Language
                break;
            case InGameICChatType.Whisper:
                SendEntityWhisper(source, message, range, null, nameOverride, language, hideLog, ignoreActionBlocker); // Einstein Engines - Language
                break;
            case InGameICChatType.Emote:
                SendEntityEmote(source, message, range, nameOverride, language, hideLog: hideLog, ignoreActionBlocker: ignoreActionBlocker); // Einstein Engines - Language
                break;
        }
    }

    public void TrySendInGameOOCMessage(
        EntityUid source,
        string message,
        InGameOOCChatType type,
        bool hideChat,
        IConsoleShell? shell = null,
        ICommonSession? player = null
        )
    {
        if (type != InGameOOCChatType.Looc) message = Content.Server._WG.NanoChat.WGEmojiFilter.Strip(message); // WOLFGATE(NanoChat): emoji are for ColoTalk, OOC and LOOC
        // WOLFGATE(ChatLimits): LOOC takes the in-character length limit; dead chat keeps the OOC one
        if (!CanSendInGame(message, shell, player, type == InGameOOCChatType.Looc ? _configurationManager.GetCVar(WGChatLimitCVars.IcMaxMessageLength) : null))
            return;

        if (player != null && _chatManager.HandleRateLimit(player) != RateLimitStatus.Allowed)
            return;

        if (player != null && _chatManager.WgHandleCharRateLimit(player, message.Length) != RateLimitStatus.Allowed) // WOLFGATE(ChatLimits): long messages count by size too
            return;

        // It doesn't make any sense for a non-player to send in-game OOC messages, whereas non-players may be sending
        // in-game IC messages.
        if (player?.AttachedEntity is not { Valid: true } entity || source != entity)
            return;

        message = SanitizeInGameOOCMessage(message);

        // WOLFGATE(StaffMentions) START: staff pings; the username stays out of LOOC and dead chat
        using var wgMentions = EntityManager.System<Content.Server._WG.StaffMentions.WGStaffMentionSystem>().Begin(player, message, true, out message);
        if (message.Length == 0)
            return;
        // WOLFGATE END

        var sendType = type;
        // If dead player LOOC is disabled, unless you are an admin with Moderator perms, send dead messages to dead chat
        if ((_adminManager.IsAdmin(player) && _adminManager.HasAdminFlag(player, AdminFlags.Moderator)) // Override if admin
            || _deadLoocEnabled
            || (!HasComp<GhostComponent>(source) && !_mobStateSystem.IsDead(source))) // Check that player is not dead
        {
        }
        else
            sendType = InGameOOCChatType.Dead;

        // If crit player LOOC is disabled, don't send the message at all.
        if (!_critLoocEnabled && _mobStateSystem.IsCritical(source))
            return;

        // WOLFGATE(NanoChat) START: LOOC sent on to dead chat loses its emoji
        if (sendType == InGameOOCChatType.Dead)
        {
            message = Content.Server._WG.NanoChat.WGEmojiFilter.Strip(message);
            if (string.IsNullOrWhiteSpace(message))
            {
                _chatManager.WgRefuse(player); // the sender's client puts the text back
                return;
            }
        }
        // WOLFGATE END

        switch (sendType)
        {
            case InGameOOCChatType.Dead:
                SendDeadChat(source, player, message, hideChat);
                break;
            case InGameOOCChatType.Looc:
                SendLOOC(source, player, message, hideChat);
                break;
        }
    }

    #region Announcements

    /// <summary>
    /// Dispatches an announcement to all.
    /// </summary>
    /// <param name="message">The contents of the message</param>
    /// <param name="sender">The sender (Communications Console in Communications Console Announcement)</param>
    /// <param name="playSound">Play the announcement sound</param>
    /// <param name="colorOverride">Optional color for the announcement message</param>
    public void DispatchGlobalAnnouncement(
        string message,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null
        )
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", FormattedMessage.EscapeText(message)));
        // WOLFGATE(PlanetComms) START: sessions on a world with no mass transceiver up miss it
        if (WGDispatchGlobalReachable(message, sender, wrappedMessage, playSound, announcementSound, colorOverride))
            return;
        // WOLFGATE END
        _chatManager.ChatMessageToAll(ChatChannel.Radio, message, wrappedMessage, default, false, true, colorOverride);
        if (playSound)
        {
            _audio.PlayGlobal(announcementSound == null ? DefaultAnnouncementSound : _audio.ResolveSound(announcementSound), Filter.Broadcast(), true, AudioParams.Default.WithVolume(-2f));
        }
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Global station announcement from {sender}: {message}");
    }

    /// <summary>
    /// Dispatches an announcement to players selected by filter.
    /// </summary>
    /// <param name="filter">Filter to select players who will recieve the announcement</param>
    /// <param name="message">The contents of the message</param>
    /// <param name="source">The entity making the announcement (used to determine the station)</param>
    /// <param name="sender">The sender (Communications Console in Communications Console Announcement)</param>
    /// <param name="playDefaultSound">Play the announcement sound</param>
    /// <param name="announcementSound">Sound to play</param>
    /// <param name="colorOverride">Optional color for the announcement message</param>
    public void DispatchFilteredAnnouncement(
        Filter filter,
        string message,
        EntityUid? source = null,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");
        filter = _wgPlanetComms.Reachable(filter, source); // WOLFGATE(PlanetComms): off-world sources miss dark worlds

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", FormattedMessage.EscapeText(message)));
        _chatManager.ChatMessageToManyFiltered(filter, ChatChannel.Radio, message, wrappedMessage, source ?? default, false, true, colorOverride);
        if (playSound)
        {
            _audio.PlayGlobal(announcementSound?.ToString() ?? DefaultAnnouncementSound, filter, true, AudioParams.Default.WithVolume(-2f));
        }
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement from {sender}: {message}");
    }

    /// <summary>
    /// Dispatches an announcement on a specific station
    /// </summary>
    /// <param name="source">The entity making the announcement (used to determine the station)</param>
    /// <param name="message">The contents of the message</param>
    /// <param name="sender">The sender (Communications Console in Communications Console Announcement)</param>
    /// <param name="playDefaultSound">Play the announcement sound</param>
    /// <param name="colorOverride">Optional color for the announcement message</param>
    public void DispatchStationAnnouncement(
        EntityUid source,
        string message,
        string? sender = null,
        bool playDefaultSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", FormattedMessage.EscapeText(message)));
        var station = _stationSystem.GetOwningStation(source);

        if (station == null)
        {
            // you can't make a station announcement without a station
            return;
        }

        if (!EntityManager.TryGetComponent<StationDataComponent>(station, out var stationDataComp)) return;

        var filter = _stationSystem.GetInStation(stationDataComp);
        filter = _wgPlanetComms.Reachable(filter, source); // WOLFGATE(PlanetComms): off-world sources miss dark worlds

        _chatManager.ChatMessageToManyFiltered(filter, ChatChannel.Radio, message, wrappedMessage, source, false, true, colorOverride);

        if (playDefaultSound)
        {
            _audio.PlayGlobal(announcementSound?.ToString() ?? DefaultAnnouncementSound, filter, true, AudioParams.Default.WithVolume(-2f));
        }

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement on {station} from {sender}: {message}");
    }

    #endregion

    #region Private API

    // Goobstation - Starlight collective mind port
    private void SendCollectiveMindChat(EntityUid source, string message, CollectiveMindPrototype? collectiveMind)
    {
        if (_mobStateSystem.IsDead(source) || collectiveMind == null || message == "" || !TryComp<CollectiveMindComponent>(source, out var sourseCollectiveMindComp) || !sourseCollectiveMindComp.Minds.ContainsKey(collectiveMind.ID))
            return;

        var clients = Filter.Empty();
        var clientsSeeNames = Filter.Empty();
        var mindQuery = EntityQueryEnumerator<CollectiveMindComponent, ActorComponent>();
        while (mindQuery.MoveNext(out var uid, out var collectMindComp, out var actorComp))
        {
            if (_mobStateSystem.IsDead(uid))
                continue;

            _collectiveMind.UpdateCollectiveMind(uid, collectMindComp); // WOLFGATE(Chimera): members hear a mind before they've spoken
            if (collectMindComp.Minds.ContainsKey(collectiveMind.ID) || collectMindComp.HearAll)
            {
                if (collectMindComp.SeeAllNames)
                    clientsSeeNames.AddPlayer(actorComp.PlayerSession);
                else
                    clients.AddPlayer(actorComp.PlayerSession);
            }
        }

        var Number = $"{sourseCollectiveMindComp.Minds[collectiveMind.ID]}";

        var admins = _adminManager.ActiveAdmins
            .Select(p => p.Channel);

        message = WgStyledSpeech(source, FormattedMessage.RemoveMarkupPermissive(message)); // WOLFGATE(ChatFormatting): typed markup escaped before the wraps take it, with its colours

        string messageWrap = Loc.GetString("collective-mind-chat-wrap-message",
            ("message", message),
            ("channel", collectiveMind.LocalizedName),
            ("number", Number));
        string namedMessageWrap = Loc.GetString("collective-mind-chat-wrap-message-named",
            ("source", source),
            ("message", message),
            ("channel", collectiveMind.LocalizedName));
        string adminMessageWrap = Loc.GetString("collective-mind-chat-wrap-message-admin",
            ("source", source),
            ("message", message),
            ("channel", collectiveMind.LocalizedName),
            ("number", Number));

        message = WgUnstyled(message); // WOLFGATE(ChatFormatting): the colours are only in the wraps
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"CollectiveMind chat from {ToPrettyString(source):Player}: {message}");

        // send to normal clients
        _chatManager.ChatMessageToManyFiltered(clients,
            ChatChannel.CollectiveMind,
            message,
            collectiveMind.ShowNames ? namedMessageWrap : messageWrap,
            source,
            false,
            true,
            collectiveMind.Color);

        // send to normal clients that should always see names, aka ghosts
        _chatManager.ChatMessageToManyFiltered(clientsSeeNames,
            ChatChannel.CollectiveMind,
            message,
            namedMessageWrap,
            source,
            false,
            true,
            collectiveMind.Color);

        // FOR ADMINS
        _chatManager.ChatMessageToMany(ChatChannel.CollectiveMind,
            message,
            adminMessageWrap,
            source,
            false,
            true,
            admins,
            collectiveMind.Color);
    }

    private void SendEntitySpeak(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        string? nameOverride,
        LanguagePrototype language,
        bool hideLog = false,
        bool ignoreActionBlocker = false
        )
    {
        // WOLFGATE(RaceSkrell): the check knows the language of the line, which was _actionBlocker.CanSpeak(source)
        if (!WgCanSpeak(source, language) && !ignoreActionBlocker && WgRefuseSpeech(source)) // WOLFGATE(ChatInput): the sender's client puts the text back
            return;

        WgBeginSpeechAction(source, ref originalMessage, hideLog); // WOLFGATE(EmoteSpeech): an action typed before the words takes the verb's place

        // The Original Message [-] Einstein Engines - Language
        var message = TransformSpeech(source, originalMessage, language);

        if (message.Length == 0)
            return;

        WgRebaseStyle(source, message); // WOLFGATE(ChatFormatting): the colours follow the accented words

        var speech = GetSpeechVerb(source, message);

        // get the entity's apparent name (if no override provided).
        string name;
        ProtoId<SpeechVerbPrototype>? speechVerb = null; // WOLFGATE: a voice mask's speech style, for the wraps below
        int[]? wgVoice = null; // WOLFGATE(ChatFormatting): the character's voice colours, unless the voice is disguised
        var wgOwnVoice = false; // WOLFGATE(ChatPortraits): whether the line may carry the speaker's headshot
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            nameEv.FromRadio = true; //Mono
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
            speechVerb = nameEv.SpeechVerb; // WOLFGATE: a voice mask's speech style, for the wraps below
            wgVoice = WgVoiceColors(source, language, nameEv); // WOLFGATE(ChatFormatting)
            wgOwnVoice = WgOwnVoice(source, nameEv); // WOLFGATE(ChatPortraits)
            // Check for a speech verb override
            if (nameEv.SpeechVerb != null && _prototypeManager.TryIndex(nameEv.SpeechVerb, out var proto))
                speech = proto;
        }

        name = FormattedMessage.EscapeText(name);

        // Einstein Engines - Language begin (Sidenote: This deletes the wrap message postfix, I am unsure if this is an issue)
        //var wrappedMessage = Loc.GetString(speech.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message",
        //    ("entityName", name),
        //    ("verb", Loc.GetString(_random.Pick(speech.SpeechVerbStrings))),
        //    ("fontType", speech.FontId),
        //    ("fontSize", speech.FontSize),
        //    ("message", FormattedMessage.EscapeText(message)));
        // The chat message wrapped in a "x says y" string.

        // The chat message wrapped in a "x says y" string.
        var wrappedMessage = WrapPublicMessage(source, name, WgVoicedSpeech(source, message, wgVoice), language: language, speechVerb: speechVerb); // WOLFGATE(ChatFormatting): typed markup escaped, then emphasis and colours; with the speech style
        // The chat message obfuscated via language obfuscation.
        var obfuscated = SanitizeInGameICMessage(source, _language.ObfuscateSpeech(message, language), out var emoteStr, true, _configurationManager.GetCVar(CCVars.ChatPunctuation),
            (!CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Parent.Name == "en")
            || (CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Name == "en"));
        // WOLFGATE(ChatFormatting): typed markup escaped, then emphasis converted, after obfuscation (so ~ replacement doesn't corrupt tags)
        var wgObfuscated = WgVoicedSpeech(source, obfuscated, wgVoice);
        obfuscated = WgSafeSpeech(obfuscated);
        // The language-obfuscated message wrapped in a "x says y" string.
        var wrappedObfuscated = WrapPublicMessage(source, name, wgObfuscated, language: language, obfuscated: true, speechVerb: speechVerb); // WOLFGATE: speech style
        // WOLFGATE(ChatFormatting): emphasis now goes on the escaped words above, never on the whole wrap
        // wrappedMessage = ConvertCustomEmphasisToBBCode(wrappedMessage);
        // Einstein Engines - Language end

        // WOLFGATE: the speech style reaches a deaf listener's wrap too
        SendInVoiceRange(ChatChannel.Local, name, message, wrappedMessage, obfuscated, wrappedObfuscated, source, range, languageOverride: language, speechVerb: speechVerb, wgPortraits: wgOwnVoice); // Einstein Engines - Language // WOLFGATE(ChatPortraits): the headshot, when the voice is their own

        var ev = new EntitySpokeEvent(source, message, null, false, language); // Einstein Engines - Language
        RaiseLocalEvent(source, ev, true);
        WgEndSpeechAction(); // WOLFGATE(EmoteSpeech): the action was for this message only

        // To avoid logging any messages sent by entities that are not players, like vendors, cloning, etc.
        // Also doesn't log if hideLog is true.
        if (!HasComp<ActorComponent>(source) || hideLog)
            return;

        if (originalMessage == message)
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {ToPrettyString(source):user} as {name}: {originalMessage}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {ToPrettyString(source):user}: {originalMessage}.");
        }
        else
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {ToPrettyString(source):user} as {name}, original: {originalMessage}, transformed: {message}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {ToPrettyString(source):user}, original: {originalMessage}, transformed: {message}.");
        }
    }

    private void SendEntityWhisper(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        RadioChannelPrototype? channel,
        string? nameOverride,
        LanguagePrototype language,
        bool hideLog = false,
        bool ignoreActionBlocker = false
        )
    {
        // WOLFGATE(RaceSkrell): the check knows the language of the line, which was _actionBlocker.CanSpeak(source)
        if (!WgCanSpeak(source, language) && !ignoreActionBlocker && WgRefuseSpeech(source)) // WOLFGATE(ChatInput): the sender's client puts the text back
            return;

        var prefix = _language.GetLanguageFromPrefix(source, ref originalMessage, out var parsed, true); // Starlight: Language prefixes
        language = parsed && _language.CanSpeak(source, prefix) ? prefix : language;
        WgBeginSpeechAction(source, ref originalMessage, hideLog); // WOLFGATE(EmoteSpeech): an action before the words takes the radio verb's place

        // WOLFGATE(Speech): permissive, so a stray [ in a whisper no longer throws and drops the message
        // var message = TransformSpeech(source, FormattedMessage.RemoveMarkupOrThrow(originalMessage), language); // Einstein Engines - Language
        var message = TransformSpeech(source, FormattedMessage.RemoveMarkupPermissive(originalMessage), language); // WOLFGATE(Speech)
        if (message.Length == 0)
            return;

        WgRebaseStyle(source, message); // WOLFGATE(ChatFormatting): the colours follow the accented words

        // get the entity's name by visual identity (if no override provided).
        string nameIdentity = FormattedMessage.EscapeText(nameOverride ?? Identity.Name(source, EntityManager));
        // get the entity's name by voice (if no override provided).
        string name;
        ProtoId<SpeechVerbPrototype>? speechVerb = null; // WOLFGATE: a voice mask's speech style, for the wraps below
        int[]? wgVoice = null; // WOLFGATE(ChatFormatting): the character's voice colours, unless the voice is disguised
        var wgOwnVoice = false; // WOLFGATE(ChatPortraits): whether the line may carry the speaker's headshot
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
            speechVerb = nameEv.SpeechVerb; // WOLFGATE: a voice mask's speech style, for the wraps below
            wgVoice = WgVoiceColors(source, language, nameEv); // WOLFGATE(ChatFormatting)
            wgOwnVoice = WgOwnVoice(source, nameEv); // WOLFGATE(ChatPortraits)
        }
        name = FormattedMessage.EscapeText(name);

        var languageObfuscatedMessage = SanitizeInGameICMessage(source, _language.ObfuscateSpeech(message, language), out var emoteStr, true, _configurationManager.GetCVar(CCVars.ChatPunctuation),
            (!CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Parent.Name == "en")
            || (CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Name == "en")); // Einstein Engines - Language


        foreach (var (session, data) in GetRecipients(source, WhisperMuffledRange))
        {
            if (session.AttachedEntity is not { Valid: true } listener)
                continue;

            if (MessageRangeCheck(session, data, range) != MessageRangeCheckResult.Full)
                continue; // Won't get logged to chat, and ghosts are too far away to see the pop-up, so we just won't send it to them.

            if (WgCantHear(listener, source, language)) // WOLFGATE(RMCCore): the deaf hear no whispers
                continue;

            if (WgMoyoCantSee(listener, source, language, data.Observer)) continue; // WOLFGATE(Moyo): a whisper in light needs a line of sight too

            // Einstein Engines - Language begin
            var canUnderstandLanguage = _language.CanUnderstand(listener, language.ID);
            // How the entity perceives the message depends on whether it can understand its language
            var perceivedMessage = canUnderstandLanguage ? message : languageObfuscatedMessage;

            // Result is the intermediate message derived from the perceived one via obfuscation
            // Wrapped message is the result wrapped in an "x says y" string
            string result, wrappedMessage;
            var wgNamed = wgOwnVoice; // WOLFGATE(ChatPortraits): no headshot on a whisper from someone unknown
            if (data.Range <= WhisperClearRange || data.Observer) // WOLFGATE(Ghost): a ghost that hears all heard fragments from 2 to 5 m, and every word from further
            {
                // Scenario 1: the listener can clearly understand the message
                result = perceivedMessage;
                // WOLFGATE(ChatFormatting): typed markup escaped, then emphasis converted, after obfuscation
                result = WgVoicedSpeech(source, result, wgVoice);
                wrappedMessage = WrapWhisperMessage(source, "chat-manager-entity-whisper-wrap-message", name, result, language, speechVerb: speechVerb); // WOLFGATE: speech style
            }
            else if (_examineSystem.InRangeUnOccluded(source, listener, WhisperMuffledRange)) // UNEDIT FROM Einstein Engines - Language // They are out of date, this has been reverted to current ChatSystem
            {
                // Scenario 2: if the listener is too far, they only hear fragments of the message
                result = ObfuscateMessageReadability(perceivedMessage);
                // WOLFGATE(ChatFormatting): typed markup escaped, then emphasis converted, after obfuscation
                result = WgVoicedSpeech(source, result, nameIdentity == name ? wgVoice : null); // a hidden face's voice isn't given away
                wrappedMessage = WrapWhisperMessage(source, "chat-manager-entity-whisper-wrap-message", nameIdentity, result, language, speechVerb: speechVerb); // WOLFGATE: speech style
            }
            else
            {
                // Scenario 3: If listener is too far and has no line of sight, they can't identify the whisperer's identity
                wgNamed = false; // WOLFGATE(ChatPortraits)
                result = ObfuscateMessageReadability(perceivedMessage);
                // WOLFGATE(ChatFormatting): typed markup escaped, then emphasis converted, after obfuscation
                result = WgStyledSpeech(source, result);
                wrappedMessage = WrapWhisperMessage(source, "chat-manager-entity-whisper-unknown-wrap-message", string.Empty, result, language, speechVerb: speechVerb); // WOLFGATE: speech style
            }

            _chatManager.ChatMessageToOne(ChatChannel.Whisper, WgUnstyled(result), wrappedMessage, source, false, session.Channel, // WOLFGATE(ChatFormatting): the colours are only in the wrap
                wgPortrait: wgNamed ? WgPortrait(source, listener, session, data) : null); // WOLFGATE(ChatPortraits)
        }

        var replayWrap = WrapWhisperMessage(source, "chat-manager-entity-whisper-wrap-message", name, WgVoicedSpeech(source, message, wgVoice), language, speechVerb: speechVerb); // WOLFGATE(ChatFormatting): typed markup escaped, with its colours; with the speech style
        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Whisper, message, replayWrap, GetNetEntity(source), null, MessageRangeHideChatForReplay(range)));
        // Einstein Engines - Languages end

        var ev = new EntitySpokeEvent(source, message, channel, true, language); // Einstein Engines - Languages
        RaiseLocalEvent(source, ev, true);
        WgEndSpeechAction(); // WOLFGATE(EmoteSpeech): the action was for this message only
        if (!hideLog)
            if (originalMessage == message)
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {ToPrettyString(source):user} as {name}: {originalMessage}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {ToPrettyString(source):user}: {originalMessage}.");
            }
            else
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {ToPrettyString(source):user} as {name}, original: {originalMessage}, transformed: {message}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {ToPrettyString(source):user}, original: {originalMessage}, transformed: {message}.");
            }
    }

    private void SendEntityDirect(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        string? nameOverride,
        List<EntityUid> recipients,
        LanguagePrototype language,
        bool hideLog = false,
        bool ignoreActionBlocker = false)
    {
        // WOLFGATE(ChatFormatting): permissive, so a stray [ no longer throws and drops the message
        // var message = TransformSpeech(source, FormattedMessage.RemoveMarkupOrThrow(originalMessage), language);
        var message = TransformSpeech(source, FormattedMessage.RemoveMarkupPermissive(originalMessage), language);
        if (message.Length == 0)
            return;

        WgRebaseStyle(source, message); // WOLFGATE(ChatFormatting): the colours follow the accented words

        string name;
        ProtoId<SpeechVerbPrototype>? speechVerb = null; // WOLFGATE: a voice mask's speech style, for the wraps below
        int[]? wgVoice = null; // WOLFGATE(ChatFormatting): the character's voice colours, unless the voice is disguised
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
            speechVerb = nameEv.SpeechVerb; // WOLFGATE: a voice mask's speech style, for the wraps below
            wgVoice = WgVoiceColors(source, language, nameEv); // WOLFGATE(ChatFormatting)
        }
        name = FormattedMessage.EscapeText(name);

        var languageObfuscatedMessage = SanitizeInGameICMessage(source, _language.ObfuscateSpeech(message, language), out var emoteStr, true, _configurationManager.GetCVar(CCVars.ChatPunctuation),
            (!CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Parent.Name == "en")
            || (CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Name == "en")); // Einstein Engines - Language


        foreach (var (session, data) in GetRecipients(source, WhisperMuffledRange))
        {
            if (session.AttachedEntity is not { Valid: true } listener)
                continue;

            // Einstein Engines - Language begin
            var canUnderstandLanguage = _language.CanUnderstand(listener, language.ID);
            // How the entity perceives the message depends on whether it can understand its language
            var perceivedMessage = canUnderstandLanguage ? message : languageObfuscatedMessage;

            if (MessageRangeCheck(session, data, range) != MessageRangeCheckResult.Full ||
                !recipients.Contains(listener) &&
                !HasComp<GhostComponent>(listener))
                continue;

            var wrappedMessage = WrapWhisperMessage(source, "chat-manager-entity-whisper-wrap-message", name, WgVoicedSpeech(source, perceivedMessage, wgVoice), language, speechVerb: speechVerb); // WOLFGATE(ChatFormatting): typed markup escaped, with its colours; with the speech style
            _chatManager.ChatMessageToOne(ChatChannel.CollectiveMind, message, wrappedMessage, source, false, session.Channel);
        }

        if (!hideLog)
            if (originalMessage == message)
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Direct messaged from {ToPrettyString(source):user} as {name}: {originalMessage}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Direct messaged from {ToPrettyString(source):user}: {originalMessage}.");
            }
            else
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                        $"Direct messaged from {ToPrettyString(source):user} as {name}, original: {originalMessage}, transformed: {message}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                        $"Direct messaged from {ToPrettyString(source):user}, original: {originalMessage}, transformed: {message}.");
            }
    }

    private void SendEntityEmote(
        EntityUid source,
        string action,
        ChatTransmitRange range,
        string? nameOverride,
        LanguagePrototype language,
        bool hideLog = false,
        bool checkEmote = true,
        bool ignoreActionBlocker = false,
        NetUserId? author = null
        )
    {
        if (!_actionBlocker.CanEmote(source) && !ignoreActionBlocker && WgRefuseSpeech(source)) // WOLFGATE(ChatInput): the sender's client puts the text back
            return;

        // get the entity's apparent name (if no override provided).
        var ent = Identity.Entity(source, EntityManager);
        string name = FormattedMessage.EscapeText(nameOverride ?? Name(ent));

        // WOLFGATE(Emotes) START: a typed trigger word like *salute shows that emote's own message
        var typedAction = action;
        if (checkEmote)
            action = ResolveTypedEmote(source, action);
        // WOLFGATE END

        // WOLFGATE(EmoteSpeech) START: words in quotes in a typed emote are spoken aloud
        if (checkEmote && WgTrySendEmoteSpeech(source, name, ent, action, range, author, language, hideLog))
        {
            TryEmoteChatInput(source, typedAction);
            return;
        }
        // WOLFGATE END

        // Emotes use Identity.Name, since it doesn't actually involve your voice at all.
        // WOLFGATE(ChatFormatting) START: markup stripped without throwing, what's left escaped, then emphasis converted
        // var cleanAction = FormattedMessage.RemoveMarkupOrThrow(action);
        // cleanAction = ConvertCustomEmphasisToBBCode(cleanAction);
        // The wrap is italic, so bold in an emote is bold italic.
        // Only a typed emote has colours; one the game sends is plain.
        var cleanAction = FormattedMessage.RemoveMarkupPermissive(action);
        cleanAction = checkEmote ? WgStyledSpeech(source, cleanAction, italic: true) : WgSafeSpeech(cleanAction, italic: true);
        // WOLFGATE END
        var wrappedMessage = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", name),
            ("entity", ent),
            ("message", cleanAction));

        if (checkEmote)
            TryEmoteChatInput(source, typedAction); // WOLFGATE(Emotes): match the trigger on what was typed
        SendInVoiceRange(ChatChannel.Emotes, name, action, wrappedMessage, obfuscated: "", obfuscatedWrappedMessage: "", source, range, author, wgPortraits: nameOverride == null && WgOwnVoice(source)); // Einstein Engines - Language // WOLFGATE(ChatPortraits): the headshot, unless the emote is under another name or voice
        if (!hideLog)
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {ToPrettyString(source):user} as {name}: {action}");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {ToPrettyString(source):user}: {action}");
    }

    // ReSharper disable once InconsistentNaming
    private void SendLOOC(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        var name = FormattedMessage.EscapeText(Identity.Name(source, EntityManager));

        if (_adminManager.IsAdmin(player))
        {
            if (!_adminLoocEnabled) return;
        }
        else if (!_loocEnabled) return;

        // If crit player LOOC is disabled, don't send the message at all.
        if (!_critLoocEnabled && _mobStateSystem.IsCritical(source))
            return;

        var wrappedMessage = Loc.GetString("chat-manager-entity-looc-wrap-message",
            ("entityName", name),
            ("message", Content.Server._WG.NanoChat.WGEmojiFilter.WrapForDisplay(FormattedMessage.EscapeText(message)))); // WOLFGATE(NanoChat): LOOC shows emoji
        wrappedMessage = Content.Server._WG.Mentors.MentorChatTag.Apply(EntityManager.System<Content.Server._WG.Mentors.WGMentorSystem>(), player, name, wrappedMessage); // WOLFGATE(Mentors): mentor tag on LOOC

        SendInVoiceRange(ChatChannel.LOOC, name, message, wrappedMessage,
            obfuscated: string.Empty,
            obfuscatedWrappedMessage: string.Empty, // will be skipped anyway
            source,
            hideChat ? ChatTransmitRange.HideChat : ChatTransmitRange.Normal,
            player.UserId,
            languageOverride: LanguageSystem.Universal); // Einstein Engines - Language
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"LOOC from {player:Player}: {message}");
        RaiseLocalEvent(new ChatWebhookEvent(ChatWebhookChannel.Looc, $"{Identity.Name(source, EntityManager)} ({player.Name})", message)); // WOLFGATE(ChatWebhook): one-way Discord webhook copy
    }

    private void SendDeadChat(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        var clients = GetDeadChatClients();
        var playerName = Name(source);
        string wrappedMessage;
        // Mono - add short title
        if (_adminManager.GetAdminData(player) is { } data)
        {
            var title = string.IsNullOrEmpty(data.ShortTitle) ? Loc.GetString("chat-manager-admin-channel-name") : data.ShortTitle;
            wrappedMessage = Loc.GetString("chat-manager-send-admin-dead-chat-wrap-message",
                ("title", title),
                ("userName", player.Channel.UserName),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Admin dead chat from {player:Player}: {message}");
        }
        else
        {
            wrappedMessage = Loc.GetString("chat-manager-send-dead-chat-wrap-message",
                ("deadChannelName", Loc.GetString("chat-manager-dead-channel-name")),
                ("playerName", (playerName)),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Dead chat from {player:Player}: {message}");
        }

        _chatManager.ChatMessageToMany(ChatChannel.Dead, message, wrappedMessage, source, hideChat, true, clients.ToList(), author: player.UserId);

        // Format author name as "Character Name (Username)" for Discord
        var discordAuthor = $"{playerName} ({player.Name})";
        _discordLink.SendMessage(message, discordAuthor, ChatChannel.Dead);
        RaiseLocalEvent(new ChatWebhookEvent(ChatWebhookChannel.Dead, discordAuthor, message)); // WOLFGATE(ChatWebhook): one-way Discord webhook copy
    }
    #endregion

    #region Utility

    private enum MessageRangeCheckResult
    {
        Disallowed,
        HideChat,
        Full
    }

    /// <summary>
    ///     If hideChat should be set as far as replays are concerned.
    /// </summary>
    private bool MessageRangeHideChatForReplay(ChatTransmitRange range)
    {
        return range == ChatTransmitRange.HideChat;
    }

    /// <summary>
    ///     Checks if a target as returned from GetRecipients should receive the message.
    ///     Keep in mind data.Range is -1 for out of range observers.
    /// </summary>
    private MessageRangeCheckResult MessageRangeCheck(ICommonSession session, ICChatRecipientData data, ChatTransmitRange range)
    {
        var initialResult = MessageRangeCheckResult.Full;
        switch (range)
        {
            case ChatTransmitRange.Normal:
                initialResult = MessageRangeCheckResult.Full;
                break;
            case ChatTransmitRange.GhostRangeLimit:
                initialResult = (data.Observer && data.Range < 0 && !_adminManager.IsAdmin(session)) ? MessageRangeCheckResult.HideChat : MessageRangeCheckResult.Full;
                break;
            case ChatTransmitRange.HideChat:
                initialResult = MessageRangeCheckResult.HideChat;
                break;
            case ChatTransmitRange.NoGhosts:
                initialResult = (data.Observer && !_adminManager.IsAdmin(session)) ? MessageRangeCheckResult.Disallowed : MessageRangeCheckResult.Full;
                break;
            // Frontier - prevent TVs from spamming the poor, poor admins
            case ChatTransmitRange.GhostRangeLimitNoAdminCheck:
                initialResult = (data.Observer && data.Range < 0) ? MessageRangeCheckResult.HideChat : MessageRangeCheckResult.Full;
                break;
            // End Frontier
        }
        var insistHideChat = data.HideChatOverride ?? false;
        var insistNoHideChat = !(data.HideChatOverride ?? true);
        if (insistHideChat && initialResult == MessageRangeCheckResult.Full)
            return MessageRangeCheckResult.HideChat;
        if (insistNoHideChat && initialResult == MessageRangeCheckResult.HideChat)
            return MessageRangeCheckResult.Full;
        return initialResult;
    }

    /// <summary>
    ///     Sends a chat message to the given players in range of the source entity.
    /// </summary>
    // WOLFGATE: the speech style reaches a deaf listener's wrap too
    private void SendInVoiceRange(ChatChannel channel, string name, string message, string wrappedMessage, string obfuscated, string obfuscatedWrappedMessage, EntityUid source, ChatTransmitRange range, NetUserId? author = null, LanguagePrototype? languageOverride = null, ProtoId<SpeechVerbPrototype>? speechVerb = null, bool wgPortraits = false) // Einstein Engines - Language // WOLFGATE(ChatPortraits): wgPortraits, the line is under the speaker's own name and voice
    {
        var language = languageOverride ?? _language.GetLanguage(source); // Einstein Engines - Language

        foreach (var (session, data) in GetRecipients(source, VoiceRange))
        {
            var entRange = MessageRangeCheck(session, data, range);
            if (entRange == MessageRangeCheckResult.Disallowed)
                continue;
            var entHideChat = entRange == MessageRangeCheckResult.HideChat;

            // Einstein Engines - Language begin
            if (session.AttachedEntity is not { Valid: true } playerEntity)
                continue;
            EntityUid listener = session.AttachedEntity.Value;
            var bubbleSource = channel is ChatChannel.Local or ChatChannel.Emotes ? data.BubbleSource ?? source : source; // WOLFGATE(Vehicles): a listener may see the speech bubble on another entity

            if (channel == ChatChannel.Local && WgMoyoCantSee(listener, source, language, data.Observer)) continue; // WOLFGATE(Moyo): speech in light needs a line of sight

            var wgPortrait = wgPortraits && !entHideChat ? WgPortrait(source, listener, session, data) : null; // WOLFGATE(ChatPortraits)

            // WOLFGATE(RMCCore) START: the deaf catch only a few letters of nearby speech
            if (channel == ChatChannel.Local && WgCantHear(listener, source, language))
            {
                var deaf = WgDeafHeard(source, name, _language.CanUnderstand(listener, language.ID) ? message : obfuscated, language, speechVerb);
                _chatManager.ChatMessageToOne(channel, deaf.Message, deaf.Wrapped, bubbleSource, entHideChat, session.Channel, author: author, wgPortrait: wgPortrait); // WOLFGATE(ChatPortraits): wgPortrait
                continue;
            }
            // WOLFGATE END

            // If the channel does not support languages, or the entity can understand the message, send the original message, otherwise send the obfuscated version
            if (channel == ChatChannel.LOOC || channel == ChatChannel.Emotes || _language.CanUnderstand(listener, language.ID))
                _chatManager.ChatMessageToOne(channel, message, wrappedMessage, bubbleSource, entHideChat, session.Channel, author: author, wgPortrait: wgPortrait); // WOLFGATE(Vehicles): bubbleSource in place of source
            else
                _chatManager.ChatMessageToOne(channel, obfuscated, obfuscatedWrappedMessage, bubbleSource, entHideChat, session.Channel, author: author, wgPortrait: wgPortrait); // WOLFGATE(Vehicles): bubbleSource in place of source
            // Einstein Engines - Language end
        }

        _replay.RecordServerMessage(new ChatMessage(channel, message, wrappedMessage, GetNetEntity(source), null, MessageRangeHideChatForReplay(range)));
    }

    /// <summary>
    ///     Returns true if the given player is 'allowed' to send the given message, false otherwise.
    /// </summary>
    private bool CanSendInGame(string message, IConsoleShell? shell = null, ICommonSession? player = null, int? limit = null) // WOLFGATE(ChatLimits): the channel's own length limit
    {
        // Non-players don't have to worry about these restrictions.
        if (player == null)
            return true;

        var mindContainerComponent = player.ContentData()?.Mind;

        if (mindContainerComponent == null)
        {
            shell?.WriteError("You don't have a mind!");
            return false;
        }

        if (player.AttachedEntity is not { Valid: true } _)
        {
            shell?.WriteError("You don't have an entity!");
            return false;
        }

        // WOLFGATE(ChatLimits) START: the channel's own length limit, when the caller names one
        // return !_chatManager.MessageCharacterLimit(player, message);
        return limit is { } max
            ? !_chatManager.MessageCharacterLimit(player, message, max)
            : !_chatManager.MessageCharacterLimit(player, message);
        // WOLFGATE END
    }

    // ReSharper disable once InconsistentNaming
    private string SanitizeInGameICMessage(EntityUid source, string message, out string? emoteStr, bool capitalize = true, bool punctuate = false, bool capitalizeTheWordI = true)
    {
        var newMessage = SanitizeMessageReplaceWords(message.Trim());

        GetRadioKeycodePrefix(source, newMessage, out newMessage, out var prefix);

        // Sanitize it first as it might change the word order
        _sanitizer.TrySanitizeEmoteShorthands(newMessage, source, out newMessage, out emoteStr);

        if (capitalize)
            newMessage = SanitizeMessageCapital(newMessage);
        if (capitalizeTheWordI)
            newMessage = SanitizeMessageCapitalizeTheWordI(newMessage, "i");
        if (punctuate)
            newMessage = SanitizeMessagePeriod(newMessage);

        return prefix + newMessage;
    }

    private string SanitizeInGameOOCMessage(string message)
    {
        var newMessage = message.Trim();
        newMessage = FormattedMessage.EscapeText(newMessage);

        return newMessage;
    }

    public string TransformSpeech(EntityUid sender, string message, LanguagePrototype language) // Einstein Engines - Language
    {
        if (!language.SpeechOverride.RequireSpeech) // Einstein Engines - Language
            return message; // Do not apply speech accents if there's no speech involved.

        var ev = new TransformSpeechEvent(sender, message);
        RaiseLocalEvent(ev);

        return ev.Message;
    }

    public bool CheckIgnoreSpeechBlocker(EntityUid sender, bool ignoreBlocker)
    {
        if (ignoreBlocker)
            return ignoreBlocker;

        var ev = new CheckIgnoreSpeechBlockerEvent(sender, ignoreBlocker);
        RaiseLocalEvent(sender, ev, true);

        return ev.IgnoreBlocker;
    }

    private IEnumerable<INetChannel> GetDeadChatClients()
    {
        return Filter.Empty()
            .AddWhereAttachedEntity(HasComp<GhostComponent>)
            .Recipients
            .Union(_adminManager.ActiveAdmins)
            .Select(p => p.Channel);
    }

    private string SanitizeMessagePeriod(string message)
    {
        if (string.IsNullOrEmpty(message))
            return message;
        // Adds a period if the last character is a letter.
        if (char.IsLetter(message[^1]))
            message += ".";
        return message;
    }

    public static readonly ProtoId<ReplacementAccentPrototype> ChatSanitize_Accent = "chatsanitize";

    public string SanitizeMessageReplaceWords(string message)
    {
        if (string.IsNullOrEmpty(message)) return message;

        var msg = message;

        // WOLFGATE(ChatFormatting) START: chat no longer turns abbreviations like omg into words
        // msg = _wordreplacement.ApplyReplacements(msg, ChatSanitize_Accent);
        // WOLFGATE END

        return msg;
    }

    // Einstein Engines - Language begin
    /// <summary>
    ///     Wraps a message sent by the specified entity into an "x says y" string.
    /// </summary>
    public string WrapPublicMessage(EntityUid source, string name, string message, LanguagePrototype? language = null, bool? obfuscated = false, ProtoId<SpeechVerbPrototype>? speechVerb = null) // WOLFGATE: speech style
    {
        // WOLFGATE: a speech style decides the bold too
        var wrapId = (_prototypeManager.TryIndex(speechVerb, out var style) ? style : GetSpeechVerb(source, FormattedMessage.RemoveMarkupPermissive(message))).Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message"; // WOLFGATE(ChatFormatting): the verb reads the words, not their emphasis tags
        return WrapMessage(wrapId, InGameICChatType.Speak, source, name, message, language, obfuscated, speechVerb); // WOLFGATE: speech style
    }

    /// <summary>
    ///     Wraps a message whispered by the specified entity into an "x whispers y" string.
    /// </summary>
    public string WrapWhisperMessage(EntityUid source, LocId defaultWrap, string entityName, string message, LanguagePrototype? language = null, bool? obfuscated = false, ProtoId<SpeechVerbPrototype>? speechVerb = null) // WOLFGATE: speech style
    {
        return WrapMessage(defaultWrap, InGameICChatType.Whisper, source, entityName, message, language, obfuscated, speechVerb); // WOLFGATE: speech style
    }

    /// <summary>
    ///     Wraps a message sent by the specified entity into the specified wrap string.
    /// </summary>
    public string WrapMessage(LocId wrapId, InGameICChatType chatType, EntityUid source, string entityName, string message, LanguagePrototype? language, bool? obfuscated = false, ProtoId<SpeechVerbPrototype>? speechVerb = null) // WOLFGATE: speech style
    {
        language ??= _language.GetLanguage(source);
        wrapId = WgWhisperActionWrap(wrapId, chatType, source); // WOLFGATE(EmoteSpeech): a whisper's action takes the place of "whispers"
        if (language.SpeechOverride.MessageWrapOverrides.TryGetValue(chatType, out var wrapOverride))
            wrapId = wrapOverride;

        var speech = GetSpeechVerb(source, FormattedMessage.RemoveMarkupPermissive(message)); // WOLFGATE(ChatFormatting): the verb reads the words, not their emphasis tags
        // WOLFGATE START: a voice mask's speech style wins, as it did before the language port dropped it here
        var masked = _prototypeManager.TryIndex(speechVerb, out var style);
        if (masked)
            speech = style!;
        var verbId = !masked && language.SpeechOverride.SpeechVerbOverrides is { } verbsOverride
            ? _random.Pick(verbsOverride).ToString()
            : _random.Pick(speech.SpeechVerbStrings);
        // WOLFGATE END
        var color = DefaultSpeakColor;
        if (language.SpeechOverride.Color is { } colorOverride)
            color = Color.InterpolateBetween(color, colorOverride, colorOverride.A);

        var namestring = entityName; // Starlight: Language icons
        if (_language.GetLanguageIcon(language, obfuscated ?? false))
            namestring = $"[icon src=\"{language.Icon}\" tooltip=\"{language.Name}\"] {entityName}";

        // WOLFGATE(ChatFont) START: a language's font, then the character's picked font, then the speech font
        // var fonttype = language.SpeechOverride.FontId ?? speech.FontId;
        // if ((language.SpeechOverride.ObfuscationFont ?? false) && (!obfuscated ?? false))
        //     fonttype = speech.FontId;
        var languageFont = language.SpeechOverride.FontId;
        if ((language.SpeechOverride.ObfuscationFont ?? false) && (!obfuscated ?? false))
            languageFont = null;
        var chatFont = languageFont == null ? CompOrNull<WGChatFontComponent>(source) : null;
        // WOLFGATE END

        // WOLFGATE(ChatFormatting): callers pass player text through WgSafeSpeech first, so its only tags are emphasis
        return Loc.GetString(wrapId,
            ("color", color),
            ("entityName", namestring),
            ("verb", WgSpeechActionVerb(source) ?? Loc.GetString(verbId)), // WOLFGATE(EmoteSpeech): an action typed before the words takes the verb's place
            ("fontType", languageFont ?? chatFont?.Font ?? speech.FontId), // WOLFGATE(ChatFont): the character's picked font, under a language's own
            ("fontSize", WGChatFontRules.ScaleSize(language.SpeechOverride.FontSize ?? speech.FontSize, chatFont)), // WOLFGATE(ChatFont): the picked font's size scale
            ("message", message));
    }
    // Einstein Engines - Language end


    /// <summary>
    ///     Returns list of players and ranges for all players withing some range. Also returns observers with a range of -1.
    /// </summary>
    private Dictionary<ICommonSession, ICChatRecipientData> GetRecipients(EntityUid source, float voiceGetRange)
    {
        // TODO proper speech occlusion

        var recipients = new Dictionary<ICommonSession, ICChatRecipientData>();
        var ghostHearing = GetEntityQuery<GhostHearingComponent>();
        var xforms = GetEntityQuery<TransformComponent>();

        var transformSource = xforms.GetComponent(source);
        var sourceMapId = transformSource.MapID;
        var sourceCoords = transformSource.Coordinates;

        foreach (var player in _playerManager.Sessions)
        {
            if (player.AttachedEntity is not { Valid: true } playerEntity)
                continue;

            var transformEntity = xforms.GetComponent(playerEntity);

            if (transformEntity.MapID != sourceMapId)
                continue;

            var observer = ghostHearing.HasComponent(playerEntity);

            // even if they are a ghost hearer, in some situations we still need the range
            if (sourceCoords.TryDistance(EntityManager, transformEntity.Coordinates, out var distance) && distance < voiceGetRange)
            {
                recipients.Add(player, new ICChatRecipientData(distance, observer));
                continue;
            }

            if (observer)
                recipients.Add(player, new ICChatRecipientData(-1, true));
        }

        RaiseLocalEvent(new ExpandICChatRecipientsEvent(source, voiceGetRange, recipients));
        EntityManager.System<Content.Server._WG.GhostHide.WGGhostHideSystem>().DropHiders(source, recipients); // WOLFGATE(GhostHide): not the ghosts that hid whoever says it
        return recipients;
    }

    public readonly record struct ICChatRecipientData(float Range, bool Observer, bool? HideChatOverride = null, EntityUid? BubbleSource = null) // WOLFGATE(Vehicles): BubbleSource, the entity this listener sees the bubble on
    {
    }

    public string ObfuscateMessageReadability(string message, float chance = DefaultObfuscationFactor) // Einstein Engines - Language
    {
        var modifiedMessage = new StringBuilder(message);

        for (var i = 0; i < message.Length; i++)
        {
            if (char.IsWhiteSpace((modifiedMessage[i])))
            {
                continue;
            }

            if (_random.Prob(1 - chance))
            {
                modifiedMessage[i] = '~';
            }
        }

        return modifiedMessage.ToString();
    }

    public string BuildGibberishString(IReadOnlyList<char> charOptions, int length)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < length; i++)
        {
            sb.Append(_random.Pick(charOptions));
        }
        return sb.ToString();
    }

    #endregion
}

/// <summary>
///     This event is raised before chat messages are sent out to clients. This enables some systems to send the chat
///     messages to otherwise out-of view entities (e.g. for multiple viewports from cameras).
/// </summary>
public record ExpandICChatRecipientsEvent(EntityUid Source, float VoiceRange, Dictionary<ICommonSession, ChatSystem.ICChatRecipientData> Recipients)
{
}

/// <summary>
///     Raised broadcast in order to transform speech.transmit
/// </summary>
public sealed class TransformSpeechEvent : EntityEventArgs
{
    public EntityUid Sender;
    public string Message;

    public TransformSpeechEvent(EntityUid sender, string message)
    {
        Sender = sender;
        Message = message;
    }
}

public sealed class CheckIgnoreSpeechBlockerEvent : EntityEventArgs
{
    public EntityUid Sender;
    public bool IgnoreBlocker;

    public CheckIgnoreSpeechBlockerEvent(EntityUid sender, bool ignoreBlocker)
    {
        Sender = sender;
        IgnoreBlocker = ignoreBlocker;
    }
}

public sealed class CheckTargetedSpeechEvent : EntityEventArgs
{
    public List<InGameICChatType> ChatTypeIgnore = new();
    public List<EntityUid> Targets = new();
    public bool WgSilenced; // WOLFGATE(RaceDiona): the line goes nowhere
}

/// <summary>
///     Raised on an entity when it speaks, either through 'say' or 'whisper'.
/// </summary>
public sealed class EntitySpokeEvent : EntityEventArgs
{
    public readonly EntityUid Source;
    public readonly string Message;
    public readonly bool IsWhisper;
    public readonly LanguagePrototype Language;

    /// <summary>
    ///     If the entity was trying to speak into a radio, this was the channel they were trying to access. If a radio
    ///     message gets sent on this channel, this should be set to null to prevent duplicate messages.
    /// </summary>
    public RadioChannelPrototype? Channel;

    public EntitySpokeEvent(EntityUid source, string message, RadioChannelPrototype? channel, bool isWhisper, LanguagePrototype language) // Einstein Engines - Language
    {
        Source = source;
        Message = message;
        Channel = channel;
        IsWhisper = isWhisper;
        Language = language;
    }
}

// The three chat type enums (InGameICChatType, InGameOOCChatType, and ChatTransmitRange) have been moved to Shared.
