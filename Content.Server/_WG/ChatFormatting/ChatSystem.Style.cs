using Content.Server._WG.ChatFormatting;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server.Chat.Systems;

// Typed colours and effects: the tags come off as a message is sent, and go back on as each listener's line is wrapped.
public sealed partial class ChatSystem
{
    [Dependency] private WGChatStyleBlockSystem _wgStyleBlocks = default!;

    /// <summary>The styling of each message being sent right now, the innermost send last.</summary>
    private readonly List<WGHeldStyle> _wgStyles = new();

    /// <summary>The styling a device is about to say a line again in, in place of reading tags from it.</summary>
    private (EntityUid Speaker, WGStyledText Words)? _wgRepeatedStyle;

    /// <summary>A message being sent: who sends it, what was typed, and its words with their styling.</summary>
    private sealed class WGHeldStyle
    {
        public EntityUid Source;
        public string Typed = string.Empty;
        public WGStyledText Words;

        /// <summary>The markup already made from <see cref="Words"/>, since many listeners hear the same version.</summary>
        public readonly Dictionary<(string Words, bool Italic), string> Written = new();
    }

    /// <summary>Puts back, when disposed, the styling that was held before a send.</summary>
    public readonly struct WGStyleScope : IDisposable
    {
        private readonly ChatSystem _chat;
        private readonly int _depth;
        private readonly (EntityUid, WGStyledText)? _repeated;

        internal WGStyleScope(ChatSystem chat, int depth, (EntityUid, WGStyledText)? repeated)
        {
            _chat = chat;
            _depth = depth;
            _repeated = repeated;
        }

        public void Dispose()
        {
            _chat._wgStyles.RemoveRange(_depth, _chat._wgStyles.Count - _depth);
            _chat._wgRepeatedStyle = _repeated;
        }
    }

    /// <summary>
    /// Takes the style tags off <paramref name="message"/> and holds what they style until the scope is disposed, for
    /// <see cref="WgStyledSpeech"/>. The tags of a blocked player, or of anyone while styling is off, are only taken off.
    /// Only a player's own message is read for tags: what a recorder, parrot or echo says again is words the game
    /// heard, and a tag in it shows as text, so a blocked player can't get colours out through one.
    /// </summary>
    public WGStyleScope WgBeginStyle(EntityUid source, ref string message, ICommonSession? player = null, bool hideLog = false)
    {
        var typed = message;
        WGStyledText words;
        if (_wgRepeatedStyle is { } repeated && repeated.Speaker == source)
        {
            words = repeated.Words.AlignTo(message);
        }
        else if (player == null && CompOrNull<ActorComponent>(source)?.PlayerSession == null)
        {
            words = new WGStyledText(message);
        }
        else
        {
            player ??= Comp<ActorComponent>(source).PlayerSession;
            words = WGChatStyle.Parse(message);
            message = words.Text;
            if (!_configurationManager.GetCVar(WGChatStyleCVars.Enabled) || _wgStyleBlocks.IsBlocked(player.UserId))
                words = new WGStyledText(message);

            words = WGChatStyle.LimitMotion(words, _configurationManager.GetCVar(WGChatStyleCVars.Motion)
                ? _configurationManager.GetCVar(WGChatStyleCVars.MotionLetters)
                : 0);

            // The other log lines have the words alone.
            if (typed != message && !hideLog)
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Styled chat from {ToPrettyString(source):user}, as typed: {typed}");
        }

        var scope = new WGStyleScope(this, _wgStyles.Count, null);
        _wgStyles.Add(new WGHeldStyle { Source = source, Typed = typed, Words = words });
        _wgRepeatedStyle = null;
        return scope;
    }

    /// <summary>Until disposed, what <paramref name="source"/> sends is plain, such as an emote a typed smiley sets off.</summary>
    private WGStyleScope WgNoStyle(EntityUid source)
    {
        return WgHoldStyle(source, default);
    }

    /// <summary>Until disposed, what <paramref name="source"/> is saying is <paramref name="words"/>, in their styling.</summary>
    private WGStyleScope WgHoldStyle(EntityUid source, WGStyledText words)
    {
        var scope = new WGStyleScope(this, _wgStyles.Count, _wgRepeatedStyle);
        _wgStyles.Add(new WGHeldStyle { Source = source, Words = words });
        return scope;
    }

    /// <summary>
    /// Until disposed, the next line <paramref name="speaker"/> says is <paramref name="message"/> in the styling
    /// <paramref name="from"/> is saying it in now, for a radio or telephone that says it again.
    /// </summary>
    public WGStyleScope WgRepeatStyle(EntityUid speaker, EntityUid from, string message)
    {
        return WgRepeatStyle(speaker, WgStyleFor(from, message));
    }

    /// <summary>Until disposed, the next line <paramref name="speaker"/> says takes the styling of <paramref name="words"/>.</summary>
    public WGStyleScope WgRepeatStyle(EntityUid speaker, WGStyledText words)
    {
        var scope = new WGStyleScope(this, _wgStyles.Count, _wgRepeatedStyle);
        // A default has no words, and nothing to match its styling to.
        _wgRepeatedStyle = (speaker, words.Text == null ? new WGStyledText(string.Empty) : words);
        return scope;
    }

    /// <summary>Takes <paramref name="words"/>, the message after accents, as what later versions are matched to.</summary>
    private void WgRebaseStyle(EntityUid source, string words)
    {
        if (_wgStyles.Count > 0 && _wgStyles[^1].Source == source)
        {
            _wgStyles[^1].Words = _wgStyles[^1].Words.AlignTo(words);
            _wgStyles[^1].Written.Clear();
        }
    }

    /// <summary>
    /// <paramref name="words"/>, a version of what <paramref name="source"/> is saying, with its styling. The motion
    /// limit is applied to this final version, since accents and replaced words can make a message longer.
    /// </summary>
    public WGStyledText WgStyleFor(EntityUid source, string words)
    {
        return _wgStyles.Count > 0 && _wgStyles[^1].Source == source
            ? WGChatStyle.LimitMotion(_wgStyles[^1].Words.AlignTo(words), WgMotionBudget())
            : new WGStyledText(words);
    }

    /// <summary>How many letters of one message may move.</summary>
    private int WgMotionBudget()
    {
        return _configurationManager.GetCVar(WGChatStyleCVars.Motion)
            ? _configurationManager.GetCVar(WGChatStyleCVars.MotionLetters)
            : 0;
    }

    /// <summary>
    /// Keeps the styling of <paramref name="whole"/> from <paramref name="start"/> on, for speech that follows a typed
    /// action, so the words take their own colours and not the action's.
    /// </summary>
    private void WgStyleFrom(EntityUid source, string whole, int start)
    {
        if (_wgStyles.Count == 0 || _wgStyles[^1].Source != source || start < 0 || start > whole.Length)
            return;

        var held = _wgStyles[^1];
        held.Words = held.Words.AlignTo(whole).Slice(start, whole.Length - start);
        held.Written.Clear();
    }

    /// <summary>As <see cref="WgSafeSpeech"/>, with the styling <paramref name="source"/> typed the message in.</summary>
    public string WgStyledSpeech(EntityUid source, string words, bool italic = false)
    {
        if (_wgStyles.Count == 0 || _wgStyles[^1].Source != source || _wgStyles[^1].Words.Styles == null)
            return WgSafeSpeech(words, italic);

        var written = _wgStyles[^1].Written;
        if (!written.TryGetValue((words, italic), out var markup))
            written[(words, italic)] = markup = WGChatEmphasis.Safe(WgStyleFor(source, words), italic);

        return markup;
    }

    /// <summary>
    /// The voice colours <paramref name="source"/> is heard in, or null for none. They are left off a voice that isn't
    /// the speaker's own, since they would give it away, and under a language's colour, which says what is spoken.
    /// </summary>
    public int[]? WgVoiceColors(EntityUid source, LanguagePrototype language, TransformSpeakerNameEvent heard)
    {
        if (heard.WgDisguised
            || language.SpeechOverride.Color != null
            || !TryComp<WGVoiceColorComponent>(source, out var voice)
            || !_configurationManager.GetCVar(WGChatStyleCVars.Enabled)
            || TryComp<ActorComponent>(source, out var actor) && _wgStyleBlocks.IsBlocked(actor.PlayerSession.UserId))
            return null;

        return voice.Colors;
    }

    /// <summary>As <see cref="WgStyledSpeech"/>, with the speaker's <paramref name="voice"/> colours where none were typed.</summary>
    private string WgVoicedSpeech(EntityUid source, string words, int[]? voice)
    {
        return WgVoicedSpeech(source, words, voice, radio: false);
    }

    /// <summary>
    /// As <see cref="WgStyledSpeech"/> for a radio line, with the speaker's <paramref name="voice"/> colours marked so that
    /// only listeners who ask for them see them.
    /// </summary>
    public string WgRadioSpeech(EntityUid source, string words, int[]? voice)
    {
        return WgVoicedSpeech(source, words, voice, radio: true);
    }

    private string WgVoicedSpeech(EntityUid source, string words, int[]? voice, bool radio)
    {
        if (voice == null)
            return WgStyledSpeech(source, words);

        // Kept with the message's own markup, since a whisper makes it again for each listener.
        if (_wgStyles.Count == 0 || _wgStyles[^1].Source != source)
            return WGChatEmphasis.Safe(WGChatStyle.Underlay(new WGStyledText(words), voice, radio));

        var written = _wgStyles[^1].Written;
        var key = ((radio ? "\u0002" : "\u0001") + words, false);
        if (!written.TryGetValue(key, out var markup))
            written[key] = markup = WGChatEmphasis.Safe(WGChatStyle.Underlay(WgStyleFor(source, words), voice, radio));

        return markup;
    }

    /// <summary>
    /// Markup without its style tag, for a message's plain text: voices, the broadcast tower and the logs read that, and
    /// the styling is only for the wrapped line.
    /// </summary>
    public static string WgUnstyled(string markup)
    {
        return WGChatStyleWire.Strip(markup);
    }

    /// <summary>A hive message with its tags as typed, since hive chat shows them as text.</summary>
    private string WgHiveText(EntityUid source, string message)
    {
        if (_wgStyles.Count == 0 || _wgStyles[^1].Source != source || message.Length == 0)
            return WgOneLine(message);

        var typed = _wgStyles[^1].Typed.Trim();
        return WgOneLine(typed.Contains('[') && typed[0] == message[0] ? typed : message);
    }

    /// <summary>
    /// A player's message on one line, unless it is an emote, which may span several. The client does this before
    /// sending; a modified one might not. A radio or hive message that started as an emote is joined when it is found.
    /// </summary>
    private static string WgFoldLines(string message, InGameICChatType type)
    {
        return type == InGameICChatType.Emote ? message : WgOneLine(message);
    }

    private static string WgOneLine(string message)
    {
        return message.Replace("\r", string.Empty).Replace('\n', ' ');
    }
}
