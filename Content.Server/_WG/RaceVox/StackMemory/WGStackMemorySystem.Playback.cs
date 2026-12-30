using System.Diagnostics.CodeAnalysis;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceVox.StackMemory;

/// <summary>
/// Pressing a stack asks the dead player, and plays the lines to the one who holds it if they agree. A no, no answer,
/// a player who left and a stack that heard nothing all end in the same silence after the same time.
/// </summary>
public sealed partial class WGStackMemorySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Open questions, by stack.</summary>
    private readonly Dictionary<EntityUid, PendingQuestion> _questions = new();

    private readonly List<EntityUid> _lapsed = new();

    private sealed class PendingQuestion
    {
        public EntityUid Holder;
        public NetUserId Finder;
        public TimeSpan Lapses;
        public WolfmedChoiceEui? Window;
    }

    private void InitializePlayback()
    {
        SubscribeLocalEvent<WGStackMemoryComponent, UseInHandEvent>(OnUseInHand, before: new[] { typeof(FoodSystem) });
        SubscribeLocalEvent<WGStackMemoryComponent, ExaminedEvent>(OnExamined);
    }

    // The same on every stack, so that it doesn't tell which ones were players.
    private void OnExamined(Entity<WGStackMemoryComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-stack-memory-examine"));
    }

    private void OnUseInHand(Entity<WGStackMemoryComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        args.Handled = true;
        TryPress(ent, args.User, actor.PlayerSession);
    }

    /// <summary>Presses the stack: asks the dead player, or says why it can't be pressed now.</summary>
    public bool TryPress(Entity<WGStackMemoryComponent> ent, EntityUid holder, ICommonSession finder)
    {
        var now = _timing.CurTime;
        string? refusal = null;
        if (HasComp<DeafComponent>(holder))
            refusal = "wg-stack-memory-deaf";
        else if (ent.Comp.PlayedTo.Contains(finder.UserId))
            refusal = "wg-stack-memory-played";
        else if (now < ent.Comp.NextAsk || _questions.ContainsKey(ent))
            refusal = "wg-stack-memory-wait";

        if (refusal != null)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, holder);
            return false;
        }

        ent.Comp.NextAsk = now + ent.Comp.AskAgain;
        var question = new PendingQuestion { Holder = holder, Finder = finder.UserId, Lapses = now + ent.Comp.AnswerTime };
        _questions[ent] = question;
        _popup.PopupEntity(Loc.GetString("wg-stack-memory-pressed"), ent, holder);

        if (ent.Comp.Lines.Count == 0 || !TryGetDeadPlayer(ent, out var dead) || dead == finder)
            return true;

        var stack = ent.Owner;
        question.Window = new WolfmedChoiceEui(new WolfmedChoiceEuiState(
                Loc.GetString("wg-stack-memory-ask-title"),
                Loc.GetString("wg-stack-memory-ask-text"),
                Loc.GetString("wg-stack-memory-ask-accept"),
                Loc.GetString("wg-stack-memory-ask-deny")),
            accepted => Answer(stack, question, accepted));
        _eui.OpenEui(question.Window, dead);
        return true;
    }

    /// <summary>The dead player's answer. A no is told to nobody: the silence comes when the time is up, as for one who left.</summary>
    private void Answer(EntityUid stack, PendingQuestion question, bool accepted)
    {
        question.Window = null;
        if (!accepted || !_questions.TryGetValue(stack, out var open) || open != question
            || !TryComp<WGStackMemoryComponent>(stack, out var memory) || !TryGetDeadPlayer((stack, memory), out _)
            || !TryGetListener(stack, question, out var session))
            return;

        _questions.Remove(stack);
        Play((stack, memory), question.Holder, session);
    }

    /// <summary>The player whose lines these are, if they are here and still dead. A player in another life counts as gone.</summary>
    private bool TryGetDeadPlayer(Entity<WGStackMemoryComponent> ent, [NotNullWhen(true)] out ICommonSession? dead)
    {
        dead = null;
        if (ent.Comp.Player is not { } player || !_players.TryGetSessionById(player, out var session)
            || session.AttachedEntity is not { } attached || !_mind.TryGetMind(session, out var mindId, out _) || mindId != ent.Comp.Mind)
            return false;

        if (attached != ent.Owner && !HasComp<GhostComponent>(attached) && !(HasComp<MobStateComponent>(attached) && _mobState.IsDead(attached)))
            return false;

        dead = session;
        return true;
    }

    /// <summary>The one who pressed the stack, if they still hold it to their ear.</summary>
    private bool TryGetListener(EntityUid stack, PendingQuestion question, [NotNullWhen(true)] out ICommonSession? session)
    {
        return _players.TryGetSessionById(question.Finder, out session) && session.AttachedEntity == question.Holder
               && _mobState.IsAlive(question.Holder) && !HasComp<DeafComponent>(question.Holder) && _hands.IsHolding(question.Holder, stack);
    }

    /// <summary>
    /// Lets one player hear the lines, garbled in the languages they don't know. It goes to them alone and isn't speech,
    /// so no radio, recorder or other stack can pass it on.
    /// </summary>
    private void Play(Entity<WGStackMemoryComponent> ent, EntityUid holder, ICommonSession session)
    {
        ent.Comp.PlayedTo.Add(session.UserId);
        Send(session, Loc.GetString("wg-stack-memory-begins"));
        foreach (var line in ent.Comp.Lines)
        {
            var words = line.Message;
            if (!_language.CanUnderstand(holder, line.Language))
                words = _language.GetLanguagePrototype(line.Language) is { } language ? _language.ObfuscateSpeech(words, language) : string.Empty;

            Send(session, Loc.GetString("wg-stack-memory-line",
                ("name", FormattedMessage.EscapeText(line.Name)),
                ("words", FormattedMessage.EscapeText(FormattedMessage.RemoveMarkupPermissive(words)))));
        }

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(holder):player} heard the last words kept in {ToPrettyString(ent):entity}");
    }

    private void Send(ICommonSession session, string line)
    {
        _chat.ChatMessageToOne(ChatChannel.Local, FormattedMessage.RemoveMarkupPermissive(line), line, EntityUid.Invalid, false, session.Channel);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_questions.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var (stack, question) in _questions)
        {
            if (now >= question.Lapses)
                _lapsed.Add(stack);
        }

        foreach (var stack in _lapsed)
        {
            if (!_questions.TryGetValue(stack, out var question))
                continue;

            Withdraw(stack);
            if (TryGetListener(stack, question, out _))
                _popup.PopupEntity(Loc.GetString("wg-stack-memory-silent"), stack, question.Holder);
        }

        _lapsed.Clear();
    }

    /// <summary>Takes back the open question about a stack, closing its window.</summary>
    private void Withdraw(EntityUid stack)
    {
        if (_questions.Remove(stack, out var question))
            question.Window?.Withdraw();
    }

    private void WithdrawAll()
    {
        foreach (var question in _questions.Values)
        {
            question.Window?.Withdraw();
        }

        _questions.Clear();
    }
}
