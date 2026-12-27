using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceOni.OpenHands;
using Content.Server.Carrying;
using Content.Server.Chat.Systems;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.Ring;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.Ring;

/// <summary>
/// The ring: drawn on the floor, a call that has to be answered, a bow, a bell and up to 90 seconds in which blows
/// between the two cost stamina and nothing else. It ends with whoever steps out, falls or runs dry. Anything real, from
/// either of them or from anyone else, calls it off, and is as real as it would be without a ring.
/// </summary>
public sealed partial class WGOniRingSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGOniForfeitSystem _forfeits = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How long a ring stays on the floor once it is over, in seconds.</summary>
    private const float Fade = 3f;

    /// <summary>Stamina this near to nothing counts as run dry. A blow in the ring never takes the last of it.</summary>
    private const float Dry = 1.5f;

    private readonly List<Bout> _bouts = new();

    /// <summary>Until when two players who finished a bout can't have another, whoever of them won.</summary>
    private readonly Dictionary<(NetUserId First, NetUserId Second), TimeSpan> _settled = new();

    /// <summary>Until when a caller whose call went unanswered can't call the same body again.</summary>
    private readonly Dictionary<(EntityUid Caller, EntityUid Target), TimeSpan> _called = new();

    private VerbCategory _category = default!;

    /// <summary>Two people in a ring, the kind of training weapon they agreed to by holding it, and what the loser owes.</summary>
    private sealed record Bout(EntityUid Host, EntityUid Guest, EntityUid Ring, WGOniForfeit Forfeit, string? Kind, WGOniRingFighterComponent Rules, TimeSpan Bell, TimeSpan End);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _category = new VerbCategory("wg-oni-ring-verbs", "/Textures/_WG/FontAwesome/Solid/users.svg.192dpi.png");
        SubscribeLocalEvent<WGOniRingFighterComponent, GetVerbsEvent<InnateVerb>>(OnOwnVerbs);
        SubscribeLocalEvent<WGOniRingFighterComponent, GetVerbsEvent<Verb>>(OnVerbsFromOthers);
        SubscribeLocalEvent<HumanoidAppearanceComponent, WGOniDrawRingDoAfterEvent>(OnDrawn);
        SubscribeLocalEvent<WGOniRingCallerComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGOniRingFighterComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGOniBoutComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGOniBoutComponent, BeforeStaminaDamageEvent>(OnTired);
        SubscribeLocalEvent<WGOniBoutComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<WGOniBoutComponent, SleepStateChangedEvent>(OnSleep);
        SubscribeLocalEvent<WGOniBoutComponent, WGPersonMovedEvent>(OnMoved);
        SubscribeLocalEvent<WGOniBoutComponent, CMDisarmEvent>(OnShoved);
        SubscribeLocalEvent<WGOniBoutComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        foreach (var bout in _bouts.ToArray())
        {
            Watch(bout, now);
        }

        var callers = EntityQueryEnumerator<WGOniRingCallerComponent>();
        while (callers.MoveNext(out var uid, out var caller))
        {
            if (now < caller.Until)
                continue;

            Rub(caller.Ring);
            RemComp<WGOniRingCallerComponent>(uid);
        }

        var over = EntityQueryEnumerator<WGOniBoutComponent>();
        while (over.MoveNext(out var uid, out var comp))
        {
            if (comp.Ends is { } ends && now >= ends)
                RemComp<WGOniBoutComponent>(uid);
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _bouts.Clear();
        _settled.Clear();
        _called.Clear();
    }

    #region Calling

    /// <summary>What an Oni can call anyone to.</summary>
    private void OnOwnVerbs(Entity<WGOniRingFighterComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || !args.CanAccess || target == ent.Owner || !HasComp<HumanoidAppearanceComponent>(target))
            return;

        foreach (var forfeit in Enum.GetValues<WGOniForfeit>())
        {
            args.Verbs.Add(new InnateVerb
            {
                Act = () => TryCall(ent, target, forfeit),
                Category = _category,
                Text = Loc.GetString(VerbText(forfeit)),
                Message = Loc.GetString("wg-oni-ring-verb-desc"),
            });
        }
    }

    /// <summary>What anyone can call an Oni to. An Oni who hides who they are isn't given away by it.</summary>
    private void OnVerbsFromOthers(Entity<WGOniRingFighterComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanInteract || !args.CanAccess || user == ent.Owner || HasComp<WGOniRingFighterComponent>(user)
            || !HasComp<HumanoidAppearanceComponent>(user) || !_strength.IsPlain(ent))
            return;

        foreach (var forfeit in Enum.GetValues<WGOniForfeit>())
        {
            args.Verbs.Add(new Verb
            {
                Act = () => TryCall(user, ent, forfeit),
                Category = _category,
                Text = Loc.GetString(VerbText(forfeit)),
                Message = Loc.GetString("wg-oni-ring-verb-desc"),
            });
        }
    }

    private static string VerbText(WGOniForfeit forfeit)
    {
        return forfeit switch
        {
            WGOniForfeit.Carry => "wg-oni-ring-verb-carry",
            WGOniForfeit.Serve => "wg-oni-ring-verb-serve",
            _ => "wg-oni-ring-verb-title",
        };
    }

    /// <summary>The numbers of a bout between two people come from whichever of them is an Oni.</summary>
    private WGOniRingFighterComponent? RulesOf(EntityUid one, EntityUid other)
    {
        return CompOrNull<WGOniRingFighterComponent>(one) ?? CompOrNull<WGOniRingFighterComponent>(other);
    }

    /// <summary>Begins to draw a ring for someone and a forfeit, or says why not.</summary>
    public bool TryCall(EntityUid caller, EntityUid target, WGOniForfeit forfeit)
    {
        if (RulesOf(caller, target) is not { } rules)
            return false;

        if (CallRefusal(caller, target, rules) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason, ("target", Identity.Entity(target, EntityManager))), caller, caller);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, caller, rules.DrawTime, new WGOniDrawRingDoAfterEvent { Forfeit = forfeit }, caller, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
            DistanceThreshold = 5f,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        // Only the call itself is for everyone, or the start of one could be shown over and over.
        _popup.PopupEntity(Loc.GetString("wg-oni-ring-drawing", ("target", Identity.Entity(target, EntityManager))), caller, caller);
        return true;
    }

    /// <summary>What keeps someone from calling this person now. Never a reason that is the other one's own.</summary>
    private string? CallRefusal(EntityUid caller, EntityUid target, WGOniRingFighterComponent rules)
    {
        if (HasComp<WGOniBoutComponent>(caller) || HasComp<WGOniRingCallerComponent>(caller))
            return "wg-oni-ring-busy";

        if (!IsFit(caller, rules) || !TryGetKind(caller, out _))
            return "wg-oni-ring-unfit";

        if (Transform(caller).GridUid is not { } grid || !HasComp<MapGridComponent>(grid) || _gravity.IsWeightless(caller))
            return "wg-oni-ring-no-floor";

        if (_called.TryGetValue((caller, target), out var until) && _timing.CurTime < until)
            return "wg-oni-ring-called-already";

        // That they know each other is only said of a face that shows.
        return IsSpared(caller, target) && _strength.IsPlain(target) ? "wg-oni-ring-spared" : null;
    }

    private void OnDrawn(Entity<HumanoidAppearanceComponent> ent, ref WGOniDrawRingDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (RulesOf(ent, target) is not { } rules || CallRefusal(ent, target, rules) != null)
            return;

        Call(ent, target, args.Forfeit, rules);
    }

    /// <summary>
    /// Asks, and puts the ring on the floor. What keeps the other one from hearing it is not told to the caller, and nobody
    /// else sees a call that was never heard.
    /// </summary>
    private void Call(EntityUid caller, EntityUid target, WGOniForfeit forfeit, WGOniRingFighterComponent rules)
    {
        var now = _timing.CurTime;
        foreach (var pair in _called.Where(entry => now >= entry.Value).Select(entry => entry.Key).ToArray())
        {
            _called.Remove(pair);
        }

        _called[(caller, target)] = now + rules.OfferTime + rules.CallWait;
        if (IsSpared(caller, target) || !_ask.TryAsk(caller, target, rules.Offers[forfeit], rules.OfferTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-ring-unheard", ("target", Identity.Entity(target, EntityManager))), caller, caller);
            return;
        }

        var call = EnsureComp<WGOniRingCallerComponent>(caller);
        call.Ring = SpawnAttachedTo(rules.Ring, _transform.GetMoverCoordinates(caller));
        call.Asked = target;
        call.Forfeit = forfeit;
        call.Until = now + rules.OfferTime;
        _popup.PopupEntity(Loc.GetString("wg-oni-ring-called", ("user", Identity.Entity(caller, EntityManager)), ("target", Identity.Entity(target, EntityManager)),
            ("forfeit", forfeit.ToString())), caller, PopupType.Large);
    }

    private void OnAccepted(Entity<WGOniRingCallerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Asked != ent.Comp.Asked || RulesOf(ent, args.Asked) is not { } rules || args.Alert != rules.Offers[ent.Comp.Forfeit])
            return;

        var (ring, forfeit) = (ent.Comp.Ring, ent.Comp.Forfeit);
        RemComp<WGOniRingCallerComponent>(ent);
        _called.Remove((ent, args.Asked));
        if (TryBegin(ent, args.Asked, ring, forfeit, out var reason))
            return;

        Rub(ring);
        _popup.PopupEntity(Loc.GetString(reason), ent, ent);
        _popup.PopupEntity(Loc.GetString(reason), args.Asked, args.Asked);
    }

    /// <summary>Has two people bow to each other at a ring. The bell comes a few seconds later.</summary>
    private bool TryBegin(EntityUid host, EntityUid guest, EntityUid ring, WGOniForfeit forfeit, out string reason)
    {
        reason = "wg-oni-ring-too-late";
        if (RulesOf(host, guest) is not { } rules || TerminatingOrDeleted(ring) || HasComp<WGOniBoutComponent>(host) || HasComp<WGOniBoutComponent>(guest)
            || IsSpared(host, guest) || !IsFit(host, rules) || !IsFit(guest, rules))
            return false;

        if (!TryGetKind(host, out var kind) || !TryGetKind(guest, out var other) || kind != other)
        {
            reason = "wg-oni-ring-uneven";
            return false;
        }

        var bell = _timing.CurTime + rules.BowTime;
        _bouts.Add(new Bout(host, guest, ring, forfeit, kind, rules, bell, bell + rules.BoutTime));
        foreach (var (uid, opponent) in new[] { (host, guest), (guest, host) })
        {
            AddComp(uid, new WGOniBoutComponent
            {
                Opponent = opponent,
                Handicapped = HasComp<WGOniRingFighterComponent>(uid) && !HasComp<WGOniRingFighterComponent>(opponent),
            });
            _chat.TrySendInGameICMessage(uid, Loc.GetString("wg-oni-ring-bow", ("target", Identity.Entity(opponent, EntityManager))),
                InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        }

        return true;
    }

    /// <summary>Whether someone is up, free and fresh enough for a bout.</summary>
    private bool IsFit(EntityUid uid, WGOniRingFighterComponent rules)
    {
        return _strength.CanKeep(uid) && TryComp<HandsComponent>(uid, out var hands) && hands.Count > 0 && !HasComp<PacifiedComponent>(uid)
               && !HasComp<WGOniFeatComponent>(uid) && !HasComp<CarryingComponent>(uid) && !HasComp<BeingCarriedComponent>(uid)
               && !(TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
               && !(TryComp<StaminaComponent>(uid, out var pool) && (pool.Critical || pool.StaminaDamage > pool.CritThreshold * (1f - rules.Fresh)));
    }

    /// <summary>
    /// The kind of training weapon someone fights with, or null for bare hands. False if they hold anything else, or wear
    /// gloves that are a weapon.
    /// </summary>
    private bool TryGetKind(EntityUid uid, out string? kind)
    {
        kind = null;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            // A grip on someone fills a hand too.
            if (HasComp<VirtualItemComponent>(held))
                continue;

            if (!TryComp<WGOniTrainingWeaponComponent>(held, out var training) || kind != null && kind != training.Kind)
                return false;

            kind = training.Kind;
        }

        var weapon = _melee.HeldWeapon(uid);
        if (weapon == uid || HasComp<VirtualItemComponent>(weapon))
            return true;

        if (!TryComp<WGOniTrainingWeaponComponent>(weapon, out var worn) || kind != null && kind != worn.Kind)
            return false;

        kind = worn.Kind;
        return true;
    }

    #endregion

    #region The bout

    private void Watch(Bout bout, TimeSpan now)
    {
        var (host, guest) = (bout.Host, bout.Guest);
        if (!TryComp<WGOniBoutComponent>(host, out var one) || !TryComp<WGOniBoutComponent>(guest, out var two)
            || !TryComp<WGOniRingComponent>(bout.Ring, out var ring) || !IsHere(host) || !IsHere(guest))
        {
            CallOff(bout, Loc.GetString("wg-oni-ring-off"));
            return;
        }

        foreach (var (uid, opponent) in new[] { (host, guest), (guest, host) })
        {
            if (!TryGetKind(uid, out var kind) || kind != null && kind != bout.Kind)
            {
                CallOff(bout, Loc.GetString("wg-oni-ring-armed", ("user", Identity.Entity(uid, EntityManager))));
                return;
            }

            if (TryComp<PullableComponent>(uid, out var pullable) && pullable.Puller is { } puller && puller != opponent)
            {
                CallOff(bout, Loc.GetString("wg-oni-ring-outsider", ("user", Identity.Entity(puller, EntityManager))));
                return;
            }
        }

        if (now < bout.Bell)
            return;

        var hostLost = HasLost(host, (bout.Ring, ring));
        var guestLost = HasLost(guest, (bout.Ring, ring));
        if (!one.Live)
        {
            if (hostLost || guestLost)
            {
                CallOff(bout, Loc.GetString("wg-oni-ring-not-in-it"));
                return;
            }

            SetLive(bout, (host, one), (guest, two), ring, true);
            _audio.PlayPvs(bout.Rules.Bell, bout.Ring);
            _popup.PopupEntity(Loc.GetString("wg-oni-ring-bell"), bout.Ring, PopupType.Large);
            return;
        }

        // Cuffed, stunned by someone or asleep is no way to lose.
        if (!hostLost && !_strength.CanKeep(host) || !guestLost && !_strength.CanKeep(guest))
            CallOff(bout, Loc.GetString("wg-oni-ring-off"));
        else if (hostLost || guestLost || now >= bout.End)
            Finish(bout, (host, one), (guest, two), ring, hostLost, guestLost);
    }

    /// <summary>Whether someone is still about to fight at all.</summary>
    private bool IsHere(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !Paused(uid) && _mobState.IsAlive(uid);
    }

    /// <summary>Out of the ring, on the floor or out of breath.</summary>
    private bool HasLost(EntityUid uid, Entity<WGOniRingComponent> ring)
    {
        if (_standing.IsDown(uid) || TryComp<StaminaComponent>(uid, out var pool) && (pool.Critical || pool.CritThreshold - pool.StaminaDamage <= Dry))
            return true;

        var here = _transform.GetMapCoordinates(uid);
        var middle = _transform.GetMapCoordinates(ring);
        return here.MapId != middle.MapId || (here.Position - middle.Position).Length() > ring.Comp.Radius
               || !_interaction.InRangeUnobstructed(uid, ring.Owner, ring.Comp.Radius + 0.5f);
    }

    private void SetLive(Bout bout, Entity<WGOniBoutComponent> host, Entity<WGOniBoutComponent> guest, WGOniRingComponent ring, bool live)
    {
        host.Comp.Live = live;
        guest.Comp.Live = live;
        ring.Live = live;
        Dirty(host);
        Dirty(guest);
        Dirty(bout.Ring, ring);
    }

    private void Finish(Bout bout, Entity<WGOniBoutComponent> host, Entity<WGOniBoutComponent> guest, WGOniRingComponent ring, bool hostLost, bool guestLost)
    {
        _bouts.Remove(bout);
        SetLive(bout, host, guest, ring, false);
        foreach (var fighter in new[] { host, guest })
        {
            fighter.Comp.Handicapped = false;
            fighter.Comp.Ends = _timing.CurTime + bout.Rules.StandDown;
            Dirty(fighter);
        }

        _audio.PlayPvs(bout.Rules.Bell, bout.Ring);
        Rub(bout.Ring);
        if (PairOf(host, guest) is { } pair)
            _settled[pair] = _timing.CurTime + bout.Rules.Mercy;

        if (hostLost == guestLost)
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-ring-draw", ("user", Identity.Entity(host, EntityManager)), ("target", Identity.Entity(guest, EntityManager))),
                bout.Ring, PopupType.Large);
            return;
        }

        var (winner, loser) = hostLost ? (guest.Owner, host.Owner) : (host.Owner, guest.Owner);
        _popup.PopupEntity(Loc.GetString("wg-oni-ring-won-popup", ("user", Identity.Entity(winner, EntityManager)), ("target", Identity.Entity(loser, EntityManager))),
            bout.Ring, PopupType.Large);
        _chat.TrySendInGameICMessage(winner, Loc.GetString("wg-oni-ring-won", ("target", Identity.Entity(loser, EntityManager))),
            InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        _forfeits.Owe(winner, loser, bout.Forfeit, bout.Rules);
    }

    /// <summary>Ends a bout with nobody the winner. From this moment the two protect each other from nothing.</summary>
    private void CallOff(Bout bout, string why)
    {
        _bouts.Remove(bout);
        RemComp<WGOniBoutComponent>(bout.Host);
        RemComp<WGOniBoutComponent>(bout.Guest);
        var said = TerminatingOrDeleted(bout.Ring) ? bout.Host : bout.Ring;
        if (!TerminatingOrDeleted(said))
            _popup.PopupEntity(why, said, PopupType.LargeCaution);

        Rub(bout.Ring);
    }

    /// <summary>The ring fades from the floor.</summary>
    private void Rub(EntityUid ring)
    {
        if (TerminatingOrDeleted(ring))
            return;

        EnsureComp<TimedDespawnComponent>(ring).Lifetime = Fade;
        if (!TryComp<WGOniRingComponent>(ring, out var comp) || !comp.Live)
            return;

        comp.Live = false;
        Dirty(ring, comp);
    }

    /// <summary>
    /// Any wound with someone's name on it ends a bout. The blows of the two never get this far, so one of theirs was dealt
    /// with something that has no place in a ring.
    /// </summary>
    private void OnDamaged(Entity<WGOniBoutComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.Origin is { } origin && origin != ent.Owner)
            Interfere(ent, origin, origin == ent.Comp.Opponent ? "wg-oni-ring-real-blow" : "wg-oni-ring-outsider");
    }

    /// <summary>
    /// Stamina that someone else takes ends a bout as a wound does, and so does whatever the opponent takes it with that has
    /// no place in a ring. Nobody's name is on what a fighter spends themselves.
    /// </summary>
    private void OnTired(Entity<WGOniBoutComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (args.Value <= 0f || (args.Source ?? args.With) is not { } what)
            return;

        var who = CompOrNull<ProjectileComponent>(what)?.Shooter ?? CompOrNull<ThrownItemComponent>(what)?.Thrower ?? what;
        if (TerminatingOrDeleted(who))
            who = what;

        if (who == ent.Owner)
            return;

        if (who != ent.Comp.Opponent)
            Interfere(ent, who, "wg-oni-ring-outsider");
        else if (what != who || args.With is { } tool && tool != who && !HasComp<WGOniTrainingWeaponComponent>(tool) && !HasComp<VirtualItemComponent>(tool))
            Interfere(ent, who, "wg-oni-ring-armed");
        else
            ent.Comp.TiredByOpponent = _timing.CurTime;
    }

    /// <summary>A stun is no way to lose, unless the opponent's own shove or blow brought it on.</summary>
    private void OnStunned(Entity<WGOniBoutComponent> ent, ref StunnedEvent args)
    {
        if (_timing.CurTime != ent.Comp.TiredByOpponent && Find(ent) is { } bout)
            CallOff(bout, Loc.GetString("wg-oni-ring-off"));
    }

    private void OnSleep(Entity<WGOniBoutComponent> ent, ref SleepStateChangedEvent args)
    {
        if (args.FellAsleep && Find(ent) is { } bout)
            CallOff(bout, Loc.GetString("wg-oni-ring-off"));
    }

    /// <summary>A push, a throw or a sweep from outside doesn't put anyone out of the ring.</summary>
    private void OnMoved(Entity<WGOniBoutComponent> ent, ref WGPersonMovedEvent args)
    {
        if (args.By != ent.Comp.Opponent)
            Interfere(ent, args.By, "wg-oni-ring-outsider");
    }

    /// <summary>Every shove asks this first, a tackle or not.</summary>
    private void OnShoved(Entity<WGOniBoutComponent> ent, ref CMDisarmEvent args)
    {
        if (args.User != ent.Comp.Opponent)
            Interfere(ent, args.User, "wg-oni-ring-outsider");
        else
            ent.Comp.TiredByOpponent = _timing.CurTime;
    }

    private void OnDetached(Entity<WGOniBoutComponent> ent, ref PlayerDetachedEvent args)
    {
        if (Find(ent) is { } bout)
            CallOff(bout, Loc.GetString("wg-oni-ring-off"));
    }

    private void Interfere(EntityUid fighter, EntityUid who, string why)
    {
        if (Find(fighter) is { } bout)
            CallOff(bout, Loc.GetString(why, ("user", Identity.Entity(who, EntityManager))));
    }

    private Bout? Find(EntityUid uid)
    {
        return _bouts.FirstOrDefault(bout => bout.Host == uid || bout.Guest == uid);
    }

    #endregion

    #region The wait

    /// <summary>Whether the players in these two bodies finished a bout against each other a while ago.</summary>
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

    private void OnRejuvenate(Entity<WGOniRingFighterComponent> ent, ref RejuvenateEvent args)
    {
        foreach (var call in _called.Keys.Where(call => call.Caller == ent.Owner || call.Target == ent.Owner).ToArray())
        {
            _called.Remove(call);
        }

        if (UserOf(ent) is not { } user)
            return;

        foreach (var pair in _settled.Keys.Where(pair => pair.First == user || pair.Second == user).ToArray())
        {
            _settled.Remove(pair);
        }
    }

    #endregion
}
