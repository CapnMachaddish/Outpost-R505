using System.Linq;
using Content.Server._WG.DownedFriend;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceProtogen.Visor;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.Stealth;
using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceProtogen.Pair;

/// <summary>
/// Pairs a Protogen with one friend who says yes. The Protogen feels whether the friend is well, hurt or down, and only
/// when they are down which way they lie. It pays for that with a shock. Either of them can end it whenever they like.
/// </summary>
public sealed partial class WGPairedFriendSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGDownedFriendSystem _downed = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGProtogenReadySystem _ready = default!;
    [Dependency] private WGProtogenVisorSystem _visor = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/Effects/crayondecals.rsi"), "heart");

    /// <summary>When each player can pair again. It belongs to the player, so a new body doesn't shorten it.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _nextPairing = new();

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPairedFriendComponent, GetVerbsEvent<InnateVerb>>(OnOwnerVerbs);
        SubscribeLocalEvent<WGPairedFriendComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGPairedFriendComponent, EmpPulseEvent>(OnOwnerPulsed);
        SubscribeLocalEvent<WGPairedFriendComponent, WGVisorLookEvent>(OnLook);
        SubscribeLocalEvent<WGPairedFriendComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPairedFriendComponent, ComponentShutdown>(OnOwnerShutdown);

        SubscribeLocalEvent<WGPairedToComponent, GetVerbsEvent<InnateVerb>>(OnFriendVerbs);
        SubscribeLocalEvent<WGPairedToComponent, EmpPulseEvent>(OnFriendPulsed);

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _nextPairing.Clear());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGPairedFriendComponent>();
        while (query.MoveNext(out var uid, out var pair))
        {
            if (pair.Pairing != null)
                Feel((uid, pair));
        }
    }

    /// <summary>Whether both players are still in the bodies they paired in.</summary>
    public bool IsPaired(Entity<WGPairedFriendComponent> ent)
    {
        return ent.Comp.Pairing is { } pairing && !TerminatingOrDeleted(pairing.Friend)
               && UserOf(ent) == pairing.Owner && UserOf(pairing.Friend) == pairing.User;
    }

    /// <summary>The player a body belongs to, there or not.</summary>
    private NetUserId? UserOf(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    private bool InReach(Entity<WGPairedFriendComponent> ent, EntityUid friend)
    {
        return Transform(ent).GridUid is { } grid && grid == Transform(friend).GridUid
               && _transform.InRange(ent.Owner, friend, ent.Comp.Range);
    }

    #region Asking and ending

    /// <summary>
    /// The question is offered on every person alike, and has the same answer for all, so it never tells who is behind a
    /// mask or whether a player is there.
    /// </summary>
    private void OnOwnerVerbs(Entity<WGPairedFriendComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (target == args.User)
        {
            if (ent.Comp.Pairing is not { } pairing)
                return;

            args.Verbs.Add(new InnateVerb
            {
                Act = () => End(ent),
                Text = Loc.GetString("wg-protogen-pair-verb-end", ("name", FormattedMessage.EscapeText(pairing.Name))),
                Icon = VerbIcon,
            });
            return;
        }

        if (!args.CanInteract || !args.CanAccess || !HasComp<HumanoidAppearanceComponent>(target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryAsk(ent, target),
            Text = Loc.GetString("wg-protogen-pair-verb-ask"),
            Message = Loc.GetString("wg-protogen-pair-verb-ask-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>The friend can always end it, hurt or bound as they may be.</summary>
    private void OnFriendVerbs(Entity<WGPairedToComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (args.Target != args.User)
            return;

        foreach (var (owner, name) in ent.Comp.Owners)
        {
            args.Verbs.Add(new InnateVerb
            {
                Act = () =>
                {
                    if (TryComp<WGPairedFriendComponent>(owner, out var pair) && pair.Pairing?.Friend == ent.Owner)
                        End((owner, pair));
                },
                Text = Loc.GetString("wg-protogen-pair-verb-end", ("name", FormattedMessage.EscapeText(name))),
                Icon = VerbIcon,
            });
        }
    }

    /// <summary>Asks someone to pair. Nothing happens until they say yes.</summary>
    public bool TryAsk(Entity<WGPairedFriendComponent> ent, EntityUid target)
    {
        if (_ready.Refuses(ent) || UserOf(ent) is not { } user)
            return false;

        if (ent.Comp.Pairing != null)
        {
            _ready.Tell(ent, "wg-protogen-pair-already");
            return false;
        }

        if (TellWait(ent, user))
            return false;

        // The asker reads the same line either way, so it never tells who has a question open already.
        var asked = _ask.TryAsk(ent, target, ent.Comp.Ask, ent.Comp.AskTime);
        _popup.PopupEntity(Loc.GetString("wg-protogen-pair-ask-self", ("target", Identity.Entity(target, EntityManager))), ent, ent);
        if (asked)
        {
            _popup.PopupEntity(Loc.GetString("wg-protogen-pair-ask-target", ("user", Identity.Entity(ent, EntityManager))), ent, target,
                PopupType.Medium);
        }

        return asked;
    }

    private bool TellWait(EntityUid uid, NetUserId user)
    {
        if (!_nextPairing.TryGetValue(user, out var next) || _timing.CurTime >= next)
            return false;

        var minutes = (int) Math.Ceiling((next - _timing.CurTime).TotalMinutes);
        _popup.PopupEntity(Loc.GetString("wg-protogen-pair-wait", ("minutes", minutes)), uid, uid);
        return true;
    }

    private void OnAccepted(Entity<WGPairedFriendComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Ask)
            return;

        // A lot can happen in twenty seconds.
        if (UserOf(ent) is not { } owner || UserOf(args.Asked) is not { } user || ent.Comp.Pairing != null
            || _nextPairing.TryGetValue(owner, out var next) && _timing.CurTime < next
            || !_mobState.IsAlive(ent) || !InReach(ent, args.Asked))
        {
            _popup.PopupEntity(Loc.GetString("wg-protogen-pair-late"), args.Asked, args.Asked);
            return;
        }

        _nextPairing[owner] = _timing.CurTime + ent.Comp.Wait;
        ent.Comp.Pairing = new WGPairing(owner, user, args.Asked, Identity.Name(args.Asked, EntityManager));
        ent.Comp.State = WGFriendState.None;
        ent.Comp.BrokenUntil = TimeSpan.Zero;
        EnsureComp<WGPairedToComponent>(args.Asked).Owners[ent] = Identity.Name(ent, EntityManager);

        _popup.PopupEntity(Loc.GetString("wg-protogen-pair-done-self", ("target", Identity.Entity(args.Asked, EntityManager))), ent, ent,
            PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-protogen-pair-done-target", ("user", Identity.Entity(ent, EntityManager))), args.Asked, args.Asked,
            PopupType.Medium);
        Feel(ent);
    }

    /// <summary>Ends a pairing and tells both.</summary>
    public void End(Entity<WGPairedFriendComponent> ent)
    {
        if (ent.Comp.Pairing is not { } pairing)
            return;

        var known = CompOrNull<WGPairedToComponent>(pairing.Friend)?.Owners.GetValueOrDefault(ent.Owner);
        var friendThere = !TerminatingOrDeleted(pairing.Friend) && UserOf(pairing.Friend) == pairing.User;
        Forget(ent);

        _popup.PopupEntity(Loc.GetString("wg-protogen-pair-ended", ("name", pairing.Name)), ent, ent);
        if (friendThere && known != null)
            _popup.PopupEntity(Loc.GetString("wg-protogen-pair-ended", ("name", known)), pairing.Friend, pairing.Friend);
    }

    private void Forget(Entity<WGPairedFriendComponent> ent)
    {
        if (ent.Comp.Pairing is not { } pairing)
            return;

        ent.Comp.Pairing = null;
        ent.Comp.State = WGFriendState.None;
        if (TryComp<WGPairedToComponent>(pairing.Friend, out var to))
        {
            to.Owners.Remove(ent);
            if (to.Owners.Count == 0)
                RemComp<WGPairedToComponent>(pairing.Friend);
        }

        if (TerminatingOrDeleted(ent))
            return;

        _alerts.ClearAlertCategory(ent, ent.Comp.Category);
        _downed.SetFriends(ent.Owner, new Dictionary<EntityUid, NetUserId>());
    }

    private void OnOwnerShutdown(Entity<WGPairedFriendComponent> ent, ref ComponentShutdown args)
    {
        Forget(ent);
    }

    #endregion

    #region The link

    private void Feel(Entity<WGPairedFriendComponent> ent)
    {
        if (!IsPaired(ent) || ent.Comp.Pairing is not { } pairing)
        {
            End(ent);
            return;
        }

        var state = Read(ent, pairing.Friend);
        if (state == ent.Comp.State)
            return;

        var before = ent.Comp.State;
        ent.Comp.State = state;
        if (ent.Comp.Alerts.TryGetValue(state, out var alert))
            _alerts.ShowAlert(ent, alert);

        // The way is given only while the friend is down.
        var friends = new Dictionary<EntityUid, NetUserId>();
        if (state == WGFriendState.Down)
            friends[pairing.Friend] = pairing.User;
        _downed.SetFriends(ent.Owner, friends);

        if (state == WGFriendState.Down && before is WGFriendState.Well or WGFriendState.Hurt)
            Shock(ent);
    }

    private WGFriendState Read(Entity<WGPairedFriendComponent> ent, EntityUid friend)
    {
        if (_timing.CurTime < ent.Comp.BrokenUntil || _cloaks.IsCloaked(friend) || !InReach(ent, friend))
            return WGFriendState.Lost;

        if (_downed.IsDowned(friend))
            return WGFriendState.Down;

        return TryComp<DamageableComponent>(friend, out var damage) && damage.TotalDamage >= ent.Comp.HurtAt
            ? WGFriendState.Hurt
            : WGFriendState.Well;
    }

    private void Shock(Entity<WGPairedFriendComponent> ent)
    {
        if (!_mobState.IsAlive(ent))
            return;

        ent.Comp.ShockUntil = _timing.CurTime + ent.Comp.ShockTime;
        _stun.TrySlowdown(ent, ent.Comp.ShockTime, true, ent.Comp.ShockSpeed, ent.Comp.ShockSpeed);
        _popup.PopupEntity(Loc.GetString("wg-protogen-pair-shock"), ent, ent, PopupType.LargeCaution);
    }

    private void OnOwnerPulsed(Entity<WGPairedFriendComponent> ent, ref EmpPulseEvent args)
    {
        Break(ent);
    }

    private void OnFriendPulsed(Entity<WGPairedToComponent> ent, ref EmpPulseEvent args)
    {
        foreach (var owner in ent.Comp.Owners.Keys.ToArray())
        {
            if (TryComp<WGPairedFriendComponent>(owner, out var pair) && pair.Pairing?.Friend == ent.Owner)
                Break((owner, pair));
        }
    }

    private void Break(Entity<WGPairedFriendComponent> ent)
    {
        if (ent.Comp.Pairing == null)
            return;

        ent.Comp.BrokenUntil = _timing.CurTime + ent.Comp.BreakTime;
        _ready.Tell(ent, "wg-protogen-pair-broken");
        Feel(ent);
    }

    #endregion

    #region The visor

    private void OnLook(Entity<WGPairedFriendComponent> ent, ref WGVisorLookEvent args)
    {
        if (_timing.CurTime < ent.Comp.ShockUntil)
            args.Show(WGVisorEffect.Glitch);
    }

    private void OnExamined(Entity<WGPairedFriendComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.State is WGFriendState.None or WGFriendState.Lost
            || ent.Comp.Pairing is not { } pairing || !_mobState.IsAlive(ent) || !_visor.IsVisible(ent))
            return;

        args.PushMarkup(Loc.GetString(args.Examiner == pairing.Friend ? "wg-protogen-pair-examine-you" : "wg-protogen-pair-examine",
            ("target", Identity.Entity(ent, EntityManager))));
    }

    #endregion
}
