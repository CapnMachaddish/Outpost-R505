using Content.Server._WG.Wolfmed.Life;
using Content.Server.EUI;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>
/// Ask to Feed: the hemophage asks a person in reach, who answers in a yes/no window. A yes starts a short feed the donor
/// can walk away from; a no, no answer, or nobody there to answer all read the same to the asker.
/// </summary>
public sealed partial class WGHemophageSystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    /// <summary>Open asks, by the person asked; a person is asked by one hemophage at a time.</summary>
    private readonly Dictionary<EntityUid, PendingAsk> _asks = new();

    private readonly List<EntityUid> _lapsedAsks = new();

    private sealed class PendingAsk
    {
        public EntityUid Asker;
        public TimeSpan Lapses;
        public WolfmedChoiceEui? Eui;
    }

    private void InitializeAsk()
    {
        SubscribeLocalEvent<WGHemophageDrainerComponent, WGHemophageAskFeedActionEvent>(OnAskAction);
        SubscribeLocalEvent<WGHemophageDrainerComponent, WGHemophageWillingFeedDoAfterEvent>(OnWillingFeedDoAfter);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnAskRoundRestart);
    }

    private void OnAskAction(Entity<WGHemophageDrainerComponent> ent, ref WGHemophageAskFeedActionEvent args)
    {
        if (args.Handled)
            return;

        var donor = args.Target;
        if (donor == ent.Owner || !HasComp<HumanoidAppearanceComponent>(donor) || !HasComp<MobStateComponent>(donor))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-no-target"), ent, ent, PopupType.SmallCaution);
            return;
        }

        var shown = Identity.Entity(donor, EntityManager);
        foreach (var pending in _asks.Values)
        {
            if (pending.Asker != ent.Owner)
                continue;

            _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-pending"), ent, ent, PopupType.SmallCaution);
            return;
        }

        var now = _timing.CurTime;
        if (ent.Comp.NextAsk.TryGetValue(donor, out var next) && now < next)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-wait", ("target", shown)), ent, ent, PopupType.SmallCaution);
            return;
        }

        if (!CanFeedOn(ent, donor, out var declined) && !declined)
            return;

        args.Handled = true;
        ent.Comp.NextAsk[donor] = now + ent.Comp.AskCooldown;
        _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-sent", ("target", shown)), ent, ent);

        // Someone else is already asking: this one is turned down like any other.
        if (_asks.ContainsKey(donor))
        {
            Declined(ent, donor);
            return;
        }

        var ask = new PendingAsk { Asker = ent, Lapses = now + ent.Comp.AskTimeout };
        _asks[donor] = ask;

        // Nobody to answer, or someone the tongue won't touch, who is never asked: a refusal comes after a while, as a
        // player's would.
        if (declined || !TryComp<ActorComponent>(donor, out var actor) || _mobState.IsIncapacitated(donor))
        {
            ask.Lapses = now + _random.Next(ent.Comp.AskSilentMin, ent.Comp.AskSilentMax);
            return;
        }

        var asker = ent.Owner;
        var session = actor.PlayerSession;
        var askerShown = Identity.Entity(asker, EntityManager);
        var eui = new WolfmedChoiceEui(new WolfmedChoiceEuiState(
                Loc.GetString("wg-hemophage-ask-title"),
                Loc.GetString("wg-hemophage-ask-text", ("asker", askerShown)),
                Loc.GetString("wg-hemophage-ask-accept", ("asker", askerShown)),
                Loc.GetString("wg-hemophage-ask-deny")),
            accepted => OnAskAnswered(donor, asker, accepted && session.AttachedEntity == donor));
        ask.Eui = eui;
        _eui.OpenEui(eui, session);
    }

    /// <summary>The person asked answered, or closed the window: a yes starts the feed, anything else is a no.</summary>
    private void OnAskAnswered(EntityUid donor, EntityUid asker, bool accepted)
    {
        if (!_asks.TryGetValue(donor, out var ask) || ask.Asker != asker)
            return;

        // The window is closing by itself.
        _asks.Remove(donor);
        if (!accepted)
        {
            Declined(asker, donor);
            return;
        }

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(donor):player} agreed to let {ToPrettyString(asker):player} feed on them");
        StartWillingFeed(asker, donor);
    }

    /// <summary>Starts the agreed feed: a short do-after on the hemophage that breaks if either of them moves away.</summary>
    private void StartWillingFeed(EntityUid asker, EntityUid donor)
    {
        if (TerminatingOrDeleted(asker) || TerminatingOrDeleted(donor))
            return;

        var shown = Identity.Entity(donor, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-accepted", ("target", shown)), asker, asker);

        if (TryComp<WGHemophageComponent>(asker, out var hemophage) && hemophage.Dormant)
            return;

        if (!_interaction.InRangeAndAccessible(asker, donor))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-out-of-reach", ("target", shown)), asker, asker, PopupType.SmallCaution);
            return;
        }

        if (!CanFeedOn(asker, donor, out var declined))
        {
            if (declined)
                Declined(asker, donor);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, asker, Rules(asker).BiteTime, new WGHemophageWillingFeedDoAfterEvent(), asker, target: donor)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            DistanceThreshold = SharedInteractionSystem.InteractionRange,
        };
        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-feeding-donor", ("user", Identity.Entity(asker, EntityManager))),
            donor, donor);
    }

    private void OnWillingFeedDoAfter(Entity<WGHemophageDrainerComponent> ent, ref WGHemophageWillingFeedDoAfterEvent args)
    {
        if (args.Cancelled)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-stopped"), ent, ent);
            return;
        }

        if (args.Handled || args.Target is not { } donor)
            return;

        args.Handled = true;
        Feed(ent, donor, Rules(ent).WillingYield, willing: true);
    }

    /// <summary>Tells the asker no, in the same words whether the person said no, let it lapse or could not answer.</summary>
    private void Declined(EntityUid asker, EntityUid donor)
    {
        if (TerminatingOrDeleted(asker) || TerminatingOrDeleted(donor))
            return;

        var shown = Identity.Entity(donor, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-hemophage-ask-declined", ("target", shown)), asker, asker);
    }

    /// <summary>Lets asks lapse once their time is up, closing any window still open.</summary>
    private void UpdateAsks()
    {
        if (_asks.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var (donor, ask) in _asks)
        {
            if (now >= ask.Lapses)
                _lapsedAsks.Add(donor);
        }

        foreach (var donor in _lapsedAsks)
        {
            if (!_asks.Remove(donor, out var ask))
                continue;

            ask.Eui?.Withdraw();
            Declined(ask.Asker, donor);
        }

        _lapsedAsks.Clear();
    }

    /// <summary>Closes every ask this hemophage has open, without an answer.</summary>
    private void WithdrawAsksBy(EntityUid asker)
    {
        foreach (var (donor, ask) in _asks)
        {
            if (ask.Asker == asker)
                _lapsedAsks.Add(donor);
        }

        foreach (var donor in _lapsedAsks)
        {
            if (_asks.Remove(donor, out var ask))
                ask.Eui?.Withdraw();
        }

        _lapsedAsks.Clear();
    }

    private void OnAskRoundRestart(RoundRestartCleanupEvent args)
    {
        foreach (var ask in _asks.Values)
        {
            ask.Eui?.Withdraw();
        }

        _asks.Clear();
    }
}
