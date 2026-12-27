using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server._WG.InnateOrgans;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Intimacy;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>
/// Hypnotic eyes. They only work on players who turned on Hypnosis, who can snap out of it at any moment. A trance deepens
/// the longer it holds and lets the hypnotist put words in their head, but it never makes anybody do anything.
/// </summary>
public sealed partial class HypnosisSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IntimacySystem _sessions = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private ShadedEyesSystem _shade = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedArousalSystem _arousal = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WingedFlightSystem _suits = default!;

    public static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGHypnosis";
    public static readonly ProtoId<AlertPrototype> Alert = "WGEntranced";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>The longest suggestion that gets through.</summary>
    private const int MaxSuggestion = 200;

    /// <summary>How many lines there are for each depth.</summary>
    private const int Lines = 4;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHypnoticEyesComponent, InnateOrganWorkingEvent>(OnWorking);
        SubscribeLocalEvent<WGHypnoticEyesComponent, WGHypnotizeActionEvent>(OnGaze);
        SubscribeLocalEvent<WGHypnoticEyesComponent, WGHypnotizeDoAfterEvent>(OnGazed);
        SubscribeLocalEvent<WGHypnoticEyesComponent, WGSuggestActionEvent>(OnSuggest);
        SubscribeLocalEvent<WGEntrancedComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGEntrancedComponent, WGSnapOutAlertEvent>(OnSnapOut);
        SubscribeLocalEvent<WGEntrancedComponent, DamageChangedEvent>(OnDamaged);
    }

    private void OnWorking(Entity<WGHypnoticEyesComponent> ent, ref InnateOrganWorkingEvent args)
    {
        if (args.Working)
        {
            _actions.AddAction(args.Body, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
            _actions.AddAction(args.Body, ref ent.Comp.SuggestActionEntity, ent.Comp.SuggestAction, ent);
            return;
        }

        QueueDel(ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
        QueueDel(ent.Comp.SuggestActionEntity);
        ent.Comp.SuggestActionEntity = null;
    }

    private void OnGaze(Entity<WGHypnoticEyesComponent> ent, ref WGHypnotizeActionEvent args)
    {
        if (args.Handled)
            return;

        var body = args.Performer;
        if (TryComp<WGEntrancedComponent>(args.Target, out var trance) && trance.Eyes == ent.Owner)
        {
            args.Handled = true;
            End((args.Target, trance));
            return;
        }

        var optedIn = _sessions.OptedIn(body);
        if (!optedIn || !Uncovered(body))
        {
            _popup.PopupEntity(Loc.GetString(optedIn ? "wg-hypnosis-covered" : "wg-adult-organ-off"), body, body);
            return;
        }

        // One answer for every reason, so that nobody learns what a player opted in to.
        args.Handled = true;
        if (!CanEntrance(ent, body, args.Target)
            || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, body, ent.Comp.Gaze, new WGHypnotizeDoAfterEvent(), ent, target: args.Target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                DistanceThreshold = ent.Comp.Range,
                NeedHand = false,
                Hidden = true,
            }))
        {
            _popup.PopupEntity(Loc.GetString("wg-hypnosis-nothing"), body, body);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-hypnosis-start", ("target", args.Target)), body, body, PopupType.WGTrance);
        _popup.PopupEntity(Loc.GetString("wg-hypnosis-start-target", ("user", body)), body, args.Target, PopupType.WGTrance);
    }

    private void OnGazed(Entity<WGHypnoticEyesComponent> ent, ref WGHypnotizeDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } target)
            return;

        args.Handled = true;
        TryEntrance(ent, args.Args.User, target);
    }

    /// <summary>Whether eyes can put somebody under now.</summary>
    private bool CanEntrance(Entity<WGHypnoticEyesComponent> eyes, EntityUid body, EntityUid target)
    {
        return target != body
            && !HasComp<WGEntrancedComponent>(target)
            && eyes.Comp.RestUntil.GetValueOrDefault(target) <= _time.CurTime
            && Holds(body, target)
            && InSight(body, target, eyes.Comp.Range);
    }

    /// <summary>Whether a gaze can hold somebody: both opted in, neither blocked the other and nothing covers their eyes.</summary>
    private bool Holds(EntityUid body, EntityUid target)
    {
        return _sessions.OptedIn(body)
            && _sessions.Eligible(target)
            && _consent.HasStrictConsent(target, Toggle)
            && Uncovered(body)
            && Uncovered(target)
            && _sessions.MayContact(body, target);
    }

    private bool InSight(EntityUid body, EntityUid target, float range) =>
        _interaction.InRangeUnobstructed(body, target, range, popup: false);

    private bool Uncovered(EntityUid body) => !_shade.IsShaded(body) && !_suits.InHardsuit(body);

    /// <summary>Puts somebody under, if they opted in to it.</summary>
    public bool TryEntrance(Entity<WGHypnoticEyesComponent> eyes, EntityUid body, EntityUid target)
    {
        if (!CanEntrance(eyes, body, target))
            return false;

        var trance = AddComp<WGEntrancedComponent>(target);
        trance.Source = body;
        trance.Gaze = GetNetEntity(body);
        trance.Eyes = eyes;
        trance.NextCheck = _time.CurTime + CheckInterval;
        trance.NextPulse = _time.CurTime + trance.Interval;
        trance.NextLine = _time.CurTime + trance.LineInterval;
        Dirty(target, trance);
        _alerts.ShowAlert(target, Alert);
        _popup.PopupEntity(Loc.GetString("wg-hypnosis-under", ("target", target)), target, body, PopupType.WGTrance);
        _popup.PopupEntity(Loc.GetString("wg-hypnosis-under-target", ("user", body)), target, target, PopupType.WGTrance);
        _adminLog.Add(LogType.WGAnatomy, LogImpact.Low, $"{ToPrettyString(body):player} hypnotized {ToPrettyString(target):target}");
        return true;
    }

    private void OnSuggest(Entity<WGHypnoticEyesComponent> ent, ref WGSuggestActionEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(args.Performer, out var actor))
            return;

        args.Handled = true;
        var body = args.Performer;
        if (Subjects(ent).Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-hypnosis-nobody"), body, body);
            return;
        }

        _dialog.OpenDialog(actor.PlayerSession, Loc.GetString("wg-hypnosis-suggest-title"), Loc.GetString("wg-hypnosis-suggest-prompt"),
            (string text) =>
            {
                if (!TerminatingOrDeleted(ent) && CompOrNull<WGInnateOrganComponent>(ent)?.WorksIn == body && !Suggest(ent, body, text))
                    _popup.PopupEntity(Loc.GetString("wg-hypnosis-nobody"), body, body);
            });
    }

    /// <summary>How deep somebody is under a hypnotist's gaze, or null if they aren't or can't see them.</summary>
    public int? DepthUnder(EntityUid hypnotist, EntityUid subject)
    {
        return TryComp<WGEntrancedComponent>(subject, out var trance) && trance.Source == hypnotist && trance.Apart == null
            ? trance.Depth : null;
    }

    /// <summary>Has somebody under a trance stay where they are for a while. It ends with the trance.</summary>
    public void HoldStill(EntityUid subject, TimeSpan time)
    {
        if (!TryComp<WGEntrancedComponent>(subject, out var trance))
            return;

        trance.StillUntil = _time.CurTime + time;
        Dirty(subject, trance);
        _speed.RefreshMovementSpeedModifiers(subject);
    }

    /// <summary>Everybody these eyes hold.</summary>
    private List<EntityUid> Subjects(EntityUid eyes)
    {
        var subjects = new List<EntityUid>();
        var query = EntityQueryEnumerator<WGEntrancedComponent>();
        while (query.MoveNext(out var uid, out var trance))
        {
            if (trance.Eyes == eyes)
                subjects.Add(uid);
        }

        return subjects;
    }

    /// <summary>Puts words in the head of everybody these eyes hold and can see. Only they and the hypnotist read them.</summary>
    /// <returns>Whether anybody got them.</returns>
    public bool Suggest(EntityUid eyes, EntityUid body, string text)
    {
        text = text.Trim();
        if (text.Length > MaxSuggestion)
            text = text[..MaxSuggestion];

        if (text.Length == 0)
            return true;

        // The dialog may have been open for a while.
        var subjects = Subjects(eyes)
            .Where(uid => Holds(body, uid) && InSight(body, uid, Comp<WGEntrancedComponent>(uid).Leash))
            .ToList();
        if (subjects.Count == 0)
            return false;

        foreach (var uid in subjects)
        {
            Tell(uid, "wg-hypnosis-suggestion", body, text);
            _adminLog.Add(LogType.WGAnatomy, LogImpact.Low,
                $"{ToPrettyString(body):player} suggested to the hypnotized {ToPrettyString(uid):target}: {text}");
        }

        Tell(body, "wg-hypnosis-suggested", body, text);
        return true;
    }

    private void Tell(EntityUid listener, string line, EntityUid body, string text)
    {
        if (!TryComp<ActorComponent>(listener, out var actor))
            return;

        var message = Loc.GetString(line, ("user", Identity.Entity(body, EntityManager)), ("text", text));
        _chat.ChatMessageToOne(ChatChannel.Emotes, message, TranceText.Markup(message), EntityUid.Invalid, false, actor.PlayerSession.Channel);
    }

    private void OnExamined(Entity<WGEntrancedComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && args.Examiner != ent.Owner && _consent.CanExamine(args.Examiner, ent))
            args.PushMarkup(Loc.GetString($"wg-hypnosis-examine-{ent.Comp.Depth}", ("user", ent.Owner)));
    }

    private void OnSnapOut(Entity<WGEntrancedComponent> ent, ref WGSnapOutAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (TryComp<WGHypnoticEyesComponent>(ent.Comp.Eyes, out var eyes))
            eyes.RestUntil[ent] = _time.CurTime + eyes.Rest;

        End(ent);
    }

    private void OnDamaged(Entity<WGEntrancedComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            End(ent);
    }

    /// <summary>Brings somebody back.</summary>
    public void End(Entity<WGEntrancedComponent> ent)
    {
        var body = ent.Comp.Source;
        RemComp(ent, ent.Comp);
        _alerts.ClearAlert(ent, Alert);
        _popup.PopupEntity(Loc.GetString("wg-hypnosis-end-target"), ent, ent, PopupType.WGTrance);
        if (!TerminatingOrDeleted(body))
            _popup.PopupEntity(Loc.GetString("wg-hypnosis-end", ("target", ent.Owner)), ent, body, PopupType.WGTrance);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _time.CurTime;
        var over = new List<Entity<WGEntrancedComponent>>();
        var query = EntityQueryEnumerator<WGEntrancedComponent>();
        while (query.MoveNext(out var uid, out var trance))
        {
            if (now < trance.NextCheck)
                continue;

            trance.NextCheck = now + CheckInterval;
            if (trance.StillUntil is { } still && now >= still)
            {
                trance.StillUntil = null;
                Dirty(uid, trance);
                _speed.RefreshMovementSpeedModifiers(uid);
            }

            if (CompOrNull<WGInnateOrganComponent>(trance.Eyes)?.WorksIn != trance.Source || !Holds(trance.Source, uid))
            {
                over.Add((uid, trance));
                continue;
            }

            if (!InSight(trance.Source, uid, trance.Leash))
            {
                if (trance.Apart == null)
                {
                    trance.Apart = now;
                    _popup.PopupEntity(Loc.GetString("wg-hypnosis-apart", ("user", trance.Source)), uid, uid, PopupType.WGTrance);
                }
                else if (now - trance.Apart >= trance.Grace)
                {
                    over.Add((uid, trance));
                }

                continue;
            }

            trance.Apart = null;
            trance.Held += CheckInterval;
            Deepen((uid, trance));

            if (now >= trance.NextLine)
            {
                trance.NextLine = now + trance.LineInterval;
                _popup.PopupEntity(Loc.GetString($"wg-hypnosis-line-{trance.Depth}-{_random.Next(Lines)}", ("user", trance.Source)), uid, uid, PopupType.WGTrance);
            }

            if (now < trance.NextPulse)
                continue;

            trance.NextPulse = now + trance.Interval;
            var limit = WGEntrancedComponent.Depths[trance.Depth].Limit;
            if (TryComp<GenitalsComponent>(uid, out var anatomy) && anatomy.Arousal < limit && !_sessions.Recovering(uid))
                _arousal.TryAdjustArousal((uid, anatomy), Math.Min(trance.Gain, limit - anatomy.Arousal), Toggle, trance.Source);
        }

        foreach (var ent in over)
        {
            End(ent);
        }
    }

    /// <summary>Takes somebody a step deeper once it has held for long enough.</summary>
    private void Deepen(Entity<WGEntrancedComponent> ent)
    {
        var next = ent.Comp.Depth + 1;
        if (next >= WGEntrancedComponent.Depths.Length || ent.Comp.Held < WGEntrancedComponent.Depths[next].After)
            return;

        ent.Comp.Depth = next;
        ent.Comp.NextLine = _time.CurTime + ent.Comp.LineInterval;
        Dirty(ent);
        _speed.RefreshMovementSpeedModifiers(ent);
        _popup.PopupEntity(Loc.GetString($"wg-hypnosis-deeper-{next}", ("target", ent.Owner)), ent, ent.Comp.Source, PopupType.WGTrance);
        _popup.PopupEntity(Loc.GetString($"wg-hypnosis-deeper-{next}-target", ("user", ent.Comp.Source)), ent, ent, PopupType.WGTrance);
    }
}
