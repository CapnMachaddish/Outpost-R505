using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server._WG.PlayerAsk;
using Content.Server.Chat.Systems;
using Content.Shared._WG.RaceOni.Challenge;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Actions.Events;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.Challenge;

/// <summary>
/// Calling someone out to arm wrestle, and who won. A fight, a shove or a step away calls it off with nobody the winner.
/// </summary>
public sealed partial class WGArmWrestleSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGArmWrestlingSystem _game = default!;
    [Dependency] private WGMealSystem _meals = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>The pause before the first push counts, so both have the window up.</summary>
    private static readonly TimeSpan Ready = TimeSpan.FromSeconds(2);

    /// <summary>A lead smaller than this, in seconds, is a draw.</summary>
    private const float Draw = 0.05f;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/users.svg.192dpi.png"));

    private readonly List<Match> _matches = new();

    /// <summary>Until when two players who finished a game can't start another, whoever of them won.</summary>
    private readonly Dictionary<(NetUserId First, NetUserId Second), TimeSpan> _settled = new();

    private sealed record Match(EntityUid Host, EntityUid Guest, float Stamina, float Range, TimeSpan Mercy, float Comfort, TimeSpan Start, TimeSpan End);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGArmWrestlerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGArmWrestlerComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGArmWrestlerComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGArmWrestlingComponent, DisarmAttemptEvent>(OnShoved);
        SubscribeLocalEvent<WGArmWrestlingComponent, CMDisarmEvent>(OnTackled);
        SubscribeLocalEvent<WGArmWrestlingComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var match in _matches.ToArray())
        {
            if (!TryComp<WGArmWrestlingComponent>(match.Host, out var host) || !TryComp<WGArmWrestlingComponent>(match.Guest, out var guest)
                || !CanWrestle(match.Host, match.Guest, match.Range))
            {
                CallOff(match);
                continue;
            }

            if (host.Yielded || guest.Yielded)
            {
                // Letting go before it starts is a no, and nobody wins anything by it.
                if (_timing.CurTime < match.Start)
                {
                    CallOff(match);
                    continue;
                }

                Finish(match, host.Yielded == guest.Yielded ? 0f : host.Yielded ? -1f : 1f);
                continue;
            }

            if (_timing.CurTime >= match.End)
            {
                Finish(match, host.Score - guest.Score);
                continue;
            }

            if (_timing.CurTime < match.Start)
                continue;

            var cost = match.Stamina * frameTime / (float) (match.End - match.Start).TotalSeconds;
            if (!_strength.Strain(match.Host, cost) || !_strength.Strain(match.Guest, cost))
                CallOff(match);
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _matches.Clear();
        _settled.Clear();
    }

    private void OnGetVerbs(Entity<WGArmWrestlerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || !args.CanAccess || target == ent.Owner || !HasComp<HumanoidAppearanceComponent>(target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryChallenge(ent, target),
            Text = Loc.GetString("wg-oni-challenge-verb"),
            Message = Loc.GetString("wg-oni-challenge-verb-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>
    /// Calls someone out, for all around to see. Whatever keeps them from hearing it is not told, nor that they
    /// wrestled someone with a covered face a while ago.
    /// </summary>
    public bool TryChallenge(Entity<WGArmWrestlerComponent> ent, EntityUid target)
    {
        if (HasComp<WGArmWrestlingComponent>(ent) || ent.Comp.Asked != null && _timing.CurTime < ent.Comp.AskedUntil)
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-challenge-open"), ent, ent);
            return false;
        }

        if (!IsFit(ent, ent.Comp.Stamina))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-challenge-unfit"), ent, ent);
            return false;
        }

        var spared = IsSpared(ent, target);
        if (spared && Identity.Name(target, EntityManager) == Name(target))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-challenge-spared", ("target", Identity.Entity(target, EntityManager))), ent, ent);
            return false;
        }

        ent.Comp.Asked = target;
        ent.Comp.AskedUntil = _timing.CurTime + ent.Comp.OfferTime;
        _popup.PopupEntity(Loc.GetString("wg-oni-challenge-called", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(target, EntityManager))), ent);
        return !spared && _ask.TryAsk(ent, target, ent.Comp.Offer, ent.Comp.OfferTime);
    }

    private void OnAccepted(Entity<WGArmWrestlerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Offer)
            return;

        ent.Comp.Asked = null;
        if (!TryStart(ent, args.Asked))
            _popup.PopupEntity(Loc.GetString("wg-oni-challenge-too-late"), args.Asked, args.Asked);
    }

    /// <summary>Has two people beside each other start a game.</summary>
    public bool TryStart(Entity<WGArmWrestlerComponent> ent, EntityUid guest)
    {
        if (HasComp<WGArmWrestlingComponent>(ent) || HasComp<WGArmWrestlingComponent>(guest) || IsSpared(ent, guest) || !CanWrestle(ent, guest, ent.Comp.Range)
            || !IsFit(ent, ent.Comp.Stamina) || !IsFit(guest, ent.Comp.Stamina))
            return false;

        var start = _timing.CurTime + Ready;
        var phase = _random.NextFloat(0f, MathF.Tau);
        _game.Begin(ent, guest, start, ent.Comp.GameTime, phase);
        _game.Begin(guest, ent, start, ent.Comp.GameTime, phase);
        _matches.Add(new Match(ent, guest, ent.Comp.Stamina, ent.Comp.Range, ent.Comp.Mercy, ent.Comp.Comfort, start, start + ent.Comp.GameTime));
        _popup.PopupEntity(Loc.GetString("wg-oni-challenge-taken", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(guest, EntityManager))),
            guest, PopupType.Medium);
        return true;
    }

    /// <summary>Whether someone has a hand free and breath enough for a whole game.</summary>
    private bool IsFit(EntityUid uid, float stamina)
    {
        return _strength.CanKeep(uid) && TryComp<HandsComponent>(uid, out var hands) && hands.CountFreeHands() > 0
               && !(TryComp<StaminaComponent>(uid, out var pool) && (pool.Critical || pool.CritThreshold - pool.StaminaDamage <= stamina));
    }

    private bool CanWrestle(EntityUid host, EntityUid guest, float range)
    {
        return !TerminatingOrDeleted(host) && !TerminatingOrDeleted(guest) && _strength.CanKeep(host) && _strength.CanKeep(guest)
               && !_combat.IsInCombatMode(host) && !_combat.IsInCombatMode(guest) && _interaction.InRangeUnobstructed(host, guest, range);
    }

    /// <summary>Whether the players in these two bodies finished a game against each other a while ago.</summary>
    private bool IsSpared(EntityUid one, EntityUid other)
    {
        return PairOf(one, other) is { } pair && _settled.TryGetValue(pair, out var until) && _timing.CurTime < until;
    }

    /// <summary>The players in two bodies, in the same order whichever way round they are asked for.</summary>
    private (NetUserId First, NetUserId Second)? PairOf(EntityUid one, EntityUid other)
    {
        if (UserOf(one) is not { } first || UserOf(other) is not { } second)
            return null;

        return first.UserId.CompareTo(second.UserId) <= 0 ? (first, second) : (second, first);
    }

    private NetUserId? UserOf(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    private void Finish(Match match, float lead)
    {
        End(match);
        if (MathF.Abs(lead) < Draw)
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-challenge-draw", ("user", Identity.Entity(match.Host, EntityManager)), ("target", Identity.Entity(match.Guest, EntityManager))), match.Host);
            return;
        }

        var (winner, loser) = lead > 0f ? (match.Host, match.Guest) : (match.Guest, match.Host);
        if (PairOf(winner, loser) is { } pair)
            _settled[pair] = _timing.CurTime + match.Mercy;

        _meals.AddComfort(winner, match.Comfort);
        var text = Loc.GetString("wg-oni-challenge-won", ("target", Identity.Entity(loser, EntityManager)));
        _popup.PopupEntity(Loc.GetString("wg-oni-challenge-won-popup", ("user", Identity.Entity(winner, EntityManager)), ("target", Identity.Entity(loser, EntityManager))),
            winner, PopupType.Medium);
        _chat.TrySendInGameICMessage(winner, text, InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
    }

    private void CallOff(Match match)
    {
        End(match);
        foreach (var uid in new[] { match.Host, match.Guest })
        {
            if (!TerminatingOrDeleted(uid))
                _popup.PopupEntity(Loc.GetString("wg-oni-challenge-off"), uid, uid);
        }
    }

    private void End(Match match)
    {
        _matches.Remove(match);
        RemComp<WGArmWrestlingComponent>(match.Host);
        RemComp<WGArmWrestlingComponent>(match.Guest);
    }

    /// <summary>A xeno's tackle takes the place of a shove and never gets as far as one.</summary>
    private void OnTackled(Entity<WGArmWrestlingComponent> ent, ref CMDisarmEvent args)
    {
        CallOff(ent);
    }

    private void OnShoved(Entity<WGArmWrestlingComponent> ent, ref DisarmAttemptEvent args)
    {
        CallOff(ent);
    }

    private void OnHit(Entity<WGArmWrestlingComponent> ent, ref WolfmedBodyHitEvent args)
    {
        CallOff(ent);
    }

    private void CallOff(EntityUid uid)
    {
        if (_matches.FirstOrDefault(match => match.Host == uid || match.Guest == uid) is { } found)
            CallOff(found);
    }

    private void OnRejuvenate(Entity<WGArmWrestlerComponent> ent, ref RejuvenateEvent args)
    {
        if (UserOf(ent) is not { } user)
            return;

        foreach (var pair in _settled.Keys.Where(pair => pair.First == user || pair.Second == user).ToArray())
        {
            _settled.Remove(pair);
        }
    }
}
