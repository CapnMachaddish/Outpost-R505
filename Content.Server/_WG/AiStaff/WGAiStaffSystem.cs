using Content.Server._WG.Cyborgs;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.AiStaff;

/// <summary>
/// Staff play with an AI from the right-click menu of its core: a voice in its wires, an alarm about nothing, a bell with
/// nobody at it. Everything they send goes to the admin log, with what the AI itself does to doors and air.
/// </summary>
public sealed partial class WGAiStaffSystem : EntitySystem
{
    /// <summary>The longest name and message a voice can have.</summary>
    private const int MaxName = 60;
    private const int MaxText = 500;

    private static readonly SoundSpecifier Bell = new SoundPathSpecifier("/Audio/Items/desk_bell_ring.ogg");
    private static readonly SoundSpecifier Whisper = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
    private static readonly Color VoiceColor = Color.FromHex("#9FE8D2");

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/ear-listen.svg.192dpi.png"));

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private WGAiAlarmSystem _alarms = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor)
            || !_admin.HasAdminFlag(actor.PlayerSession, AdminFlags.Fun)
            || !TryGetAi(args.Target, out var ai))
            return;

        var admin = actor.PlayerSession;
        var category = new VerbCategory("wg-ai-staff-category", "/Textures/_WG/FontAwesome/Solid/ear-listen.svg.192dpi.png")
        {
            Parent = VerbCategory.Admin,
        };

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-ai-staff-voice"),
            Message = Loc.GetString("wg-ai-staff-voice-message"),
            Category = category,
            Icon = Icon,
            Impact = LogImpact.Medium,
            Act = () => _dialog.OpenDialog(admin,
                Loc.GetString("wg-ai-staff-voice"),
                Loc.GetString("wg-ai-staff-voice-name"),
                Loc.GetString("wg-ai-staff-voice-text"),
                (string name, LongString text) => Speak(ai, name, text, admin)),
        });

        foreach (var kind in Enum.GetValues<WGAiAlarmKind>())
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-ai-staff-reading", ("kind", kind.ToString())),
                Message = Loc.GetString("wg-ai-staff-reading-message"),
                Category = category,
                Impact = LogImpact.Medium,
                Act = () => FalseReading(ai, kind, admin),
            });
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-ai-staff-bell"),
            Message = Loc.GetString("wg-ai-staff-bell-message"),
            Category = category,
            Impact = LogImpact.Low,
            Act = () => Ring(ai, admin),
        });
    }

    /// <summary>Asked again as something is sent, as a menu or a dialog can stay open longer than the permission lasts.</summary>
    private bool MayPlay(ICommonSession? admin) => admin == null || _admin.HasAdminFlag(admin, AdminFlags.Fun);

    /// <summary>The AI in a core, or the AI itself. It needs a player, in the core or out in a cyborg.</summary>
    private bool TryGetAi(EntityUid target, out EntityUid ai)
    {
        ai = target;
        return (HasComp<StationAiHeldComponent>(target)
                || TryComp<StationAiCoreComponent>(target, out var core)
                && _stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(target, core), out ai))
            && HasComp<ActorComponent>(_stationAi.WGBodyOf(ai));
    }

    /// <summary>Writes a line into an AI's chat, from whoever staff say it is, or from nobody. Only that player gets it.</summary>
    public bool Speak(EntityUid ai, string name, string text, ICommonSession? admin = null)
    {
        name = Short(name, MaxName);
        text = Short(text, MaxText);
        if (text.Length == 0 || !MayPlay(admin) || !TryGetPlayer(ai, out var player))
            return false;

        var line = name.Length == 0
            ? Loc.GetString("wg-ai-staff-line-nameless", ("text", text))
            : Loc.GetString("wg-ai-staff-line", ("name", name), ("text", text));
        Tell(player, line, VoiceColor);
        _audio.PlayGlobal(Whisper, player);
        Audit(admin, ai, $"spoke as \"{name}\": {text}");
        return true;
    }

    /// <summary>Puts an alarm on an AI's board that nothing on the ship raised.</summary>
    public bool FalseReading(EntityUid ai, WGAiAlarmKind kind, ICommonSession? admin = null)
    {
        if (!MayPlay(admin) || !TryGetPlayer(ai, out var player) || !_alarms.WGFalseAlarm(ai, kind, player))
            return false;

        Audit(admin, ai, $"put a false {kind} reading on the board");
        return true;
    }

    /// <summary>Rings an AI's bell with nobody there.</summary>
    public bool Ring(EntityUid ai, ICommonSession? admin = null)
    {
        if (!MayPlay(admin) || !TryGetPlayer(ai, out var player))
            return false;

        _audio.PlayGlobal(Bell, player);
        Tell(player, Loc.GetString("wg-ai-staff-bell-line"), VoiceColor);
        Audit(admin, ai, "rang the bell");
        return true;
    }

    private bool TryGetPlayer(EntityUid ai, out ICommonSession player)
    {
        player = default!;
        if (TerminatingOrDeleted(ai) || !TryComp<ActorComponent>(_stationAi.WGBodyOf(ai), out var actor))
            return false;

        player = actor.PlayerSession;
        return true;
    }

    private void Tell(ICommonSession player, string line, Color color)
    {
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", FormattedMessage.EscapeText(line)));
        _chat.ChatMessageToOne(ChatChannel.Server, line, wrapped, default, false, player.Channel, colorOverride: color);
    }

    private void Audit(ICommonSession? admin, EntityUid ai, string what)
    {
        // The session and not its name, so that the log is found by the account.
        if (admin != null)
            _adminLog.Add(LogType.WGShipAi, LogImpact.Medium, $"{admin:actor} played with {ToPrettyString(ai):player} as staff: {what}");
        else
            _adminLog.Add(LogType.WGShipAi, LogImpact.Medium, $"The server played with {ToPrettyString(ai):player} as staff: {what}");
    }

    private static string Short(string text, int length)
    {
        text = text.Trim();
        return text.Length > length ? text[..length] : text;
    }
}
