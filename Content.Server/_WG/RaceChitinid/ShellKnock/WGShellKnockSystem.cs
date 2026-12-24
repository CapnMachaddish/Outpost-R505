using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.FarCall;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._WG.RaceChitinid;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Localizations;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceChitinid.ShellKnock;

/// <summary>What a listener makes of a shell knock.</summary>
public enum WGKnockHeard : byte
{
    No,
    Knocking,
    Words,
}

/// <summary>
/// The shell knock: a few words of Chittin rapped out on the shell, which carry through walls. Those who understand the
/// language read the words. Everyone else learns only that someone knocks, and from which side. It uses the FarCall
/// module's rules for air and direction, and goes nowhere but to the people who hear it.
/// </summary>
public sealed partial class WGShellKnockSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private LanguageSystem _languages = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGChitinidBodySystem _body = default!;
    [Dependency] private WGFarCallSystem _calls = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShellKnockComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGShellKnockComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGShellKnockComponent, WGShellKnockActionEvent>(OnAction);
    }

    private void OnMapInit(Entity<WGShellKnockComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGShellKnockComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    /// <summary>Asks for the words. Left unhandled: the wait starts with the knock and not with the question.</summary>
    private void OnAction(Entity<WGShellKnockComponent> ent, ref WGShellKnockActionEvent args)
    {
        if (args.Handled || !CanKnock(ent) || !TryComp<ActorComponent>(ent, out var actor))
            return;

        var session = actor.PlayerSession;
        _dialog.OpenDialog(session,
            Loc.GetString("wg-chitinid-knock-title"),
            Loc.GetString("wg-chitinid-knock-prompt", ("words", ent.Comp.MaxWords)),
            (string typed) =>
            {
                // The dialog may outlast the body.
                if (!TerminatingOrDeleted(ent) && session.AttachedEntity == ent.Owner && TryComp<WGShellKnockComponent>(ent, out var comp))
                    TryKnock((ent.Owner, comp), typed);
            });
    }

    /// <summary>Knocks out a message, or tells the Chitinid why not.</summary>
    public bool TryKnock(Entity<WGShellKnockComponent> ent, string typed)
    {
        if (!CanKnock(ent))
            return false;

        typed = typed.Trim();
        if (typed.Length > ent.Comp.MaxLength || CountWords(typed) > ent.Comp.MaxWords)
        {
            _body.Tell(ent, Loc.GetString("wg-chitinid-knock-long", ("words", ent.Comp.MaxWords)));
            return false;
        }

        var session = CompOrNull<ActorComponent>(ent)?.PlayerSession;
        if (_chat.WgKnockedWords(ent, typed, session) is not { } words || CountWords(words) == 0)
        {
            _body.Tell(ent, Loc.GetString("wg-chitinid-knock-nothing"));
            return false;
        }

        ent.Comp.NextKnock = _timing.CurTime + ent.Comp.Cooldown;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Cooldown);
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"Shell knock from {ToPrettyString(ent.Owner):user}: {words}");

        // Those who can see the knocker see who it is.
        _body.Show(ent, Loc.GetString("wg-chitinid-knock-seen", ("user", Identity.Entity(ent, EntityManager))));

        var players = EntityQueryEnumerator<ActorComponent>();
        while (players.MoveNext(out var uid, out var actor))
        {
            if (uid == ent.Owner)
            {
                Play(ent, uid, actor.PlayerSession, null);
                Tell(uid, actor.PlayerSession, Loc.GetString("wg-chitinid-knock-self", ("words", words)), Icon(ent));
                continue;
            }

            var heard = Hears(ent, uid);
            if (heard == WGKnockHeard.No)
                continue;

            var way = _calls.WayTo(uid, ent);
            Play(ent, uid, actor.PlayerSession, way);
            if (heard == WGKnockHeard.Words)
                Tell(uid, actor.PlayerSession, Loc.GetString("wg-chitinid-knock-words", ("where", Where(way)), ("words", words)), Icon(ent));
            else
                Tell(uid, actor.PlayerSession, Loc.GetString("wg-chitinid-knock-heard", ("where", Where(way))), string.Empty);
        }

        return true;
    }

    /// <summary>
    /// What someone would make of a knock now. It carries through the hull or the ground both stand on: walls don't stop
    /// it, and a lack of air at either end does.
    /// </summary>
    public WGKnockHeard Hears(Entity<WGShellKnockComponent> ent, EntityUid listener)
    {
        if (HasComp<GhostComponent>(listener))
            return _transform.InRange(ent.Owner, listener, ent.Comp.Range) ? WGKnockHeard.Words : WGKnockHeard.No;

        if (HasComp<DeafComponent>(listener) || HasComp<SleepingComponent>(listener) || _mobState.IsIncapacitated(listener)
            || Transform(listener).GridUid != Transform(ent).GridUid
            || _calls.Reach(ent, listener, ent.Comp.Range, 0f) == null)
            return WGKnockHeard.No;

        return _languages.CanUnderstand(listener, ent.Comp.Language) ? WGKnockHeard.Words : WGKnockHeard.Knocking;
    }

    /// <summary>How many words a message has. Anything but letters, digits and apostrophes parts two words.</summary>
    public static int CountWords(string text)
    {
        var count = 0;
        var inside = false;
        foreach (var letter in text)
        {
            var part = char.IsLetterOrDigit(letter) || letter is '\'' or '’';
            if (part && !inside)
                count++;

            inside = part;
        }

        return count;
    }

    /// <summary>Whether the body can knock now, telling it why not.</summary>
    private bool CanKnock(Entity<WGShellKnockComponent> ent)
    {
        if (!_body.CanAct(ent))
            return false;

        if (Refusal(ent) is not { } refusal)
            return true;

        _body.Tell(ent, Loc.GetString(refusal));
        return false;
    }

    private string? Refusal(Entity<WGShellKnockComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextKnock)
            return "wg-chitinid-knock-soon";

        if (!_languages.CanSpeak(ent.Owner, ent.Comp.Language))
            return "wg-chitinid-knock-language";

        return _calls.Reach(ent, ent, ent.Comp.Range, 0f) == null ? "wg-chitinid-knock-air" : null;
    }

    private void Play(Entity<WGShellKnockComponent> ent, EntityUid listener, ICommonSession session, Direction? way)
    {
        // Placed by side alone: a client can read where a sound is, and the words only say which way.
        var ear = _transform.GetMapCoordinates(listener);
        _audio.PlayStatic(ent.Comp.Sound, session,
            _transform.ToCoordinates(new MapCoordinates(ear.Position + _calls.SoundOffset(listener, way), ear.MapId)));
    }

    private string Where(Direction? way)
    {
        return way is { } side
            ? Loc.GetString("wg-chitinid-knock-where", ("direction", ContentLocalizationManager.FormatDirection(side).ToLowerInvariant()))
            : Loc.GetString("wg-chitinid-knock-where-here");
    }

    /// <summary>The language's icon, as speech in it has, for those who can read the knock.</summary>
    private string Icon(Entity<WGShellKnockComponent> ent)
    {
        return _languages.GetLanguagePrototype(ent.Comp.Language) is { } language
            ? $"[icon src=\"{language.Icon}\" tooltip=\"{language.Name}\"] "
            : string.Empty;
    }

    private void Tell(EntityUid uid, ICommonSession session, string message, string icon)
    {
        _popup.PopupEntity(message, uid, uid, PopupType.Medium);
        _chatManager.ChatMessageToOne(ChatChannel.Emotes, message, icon + FormattedMessage.EscapeText(message), EntityUid.Invalid, false,
            session.Channel);
    }
}
