using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server._WG.DownedFriend;
using Content.Server._WG.PlayerAsk;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.DownedFriend;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Nutrition;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.SharedGourd;

/// <summary>
/// The gourd and those who drink from it together. A guest says yes, both stay close and peaceful for a minute, and for half
/// an hour everyone in the circle feels it when one of them goes down.
/// </summary>
public sealed partial class WGSharedGourdSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StomachSystem _stomach = default!;
    [Dependency] private WGDownedFriendSystem _downed = default!;
    [Dependency] private WGMealSystem _meals = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/flask.svg.192dpi.png"));

    private readonly List<WGSakeCircle> _circles = new();
    private bool _pouring;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSakeGourdComponent, MapInitEvent>(OnGourdInit);
        SubscribeLocalEvent<WGSakeGourdComponent, SolutionContainerChangedEvent>(OnGourdChanged);
        SubscribeLocalEvent<WGSakeGourdComponent, ExaminedEvent>(OnGourdExamined);
        SubscribeLocalEvent<WGSakeHostComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSakeHostComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGSakeHostComponent, WolfmedBodyHitEvent>(OnHostHit);
        SubscribeLocalEvent<WGTakingCupComponent, WolfmedBodyHitEvent>(OnGuestHit);
        SubscribeLocalEvent<WGDrankTogetherComponent, GetVerbsEvent<Verb>>(OnMemberVerbs);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var gourds = EntityQueryEnumerator<WGSakeGourdComponent>();
        while (gourds.MoveNext(out _, out var gourd))
        {
            if (gourd.Volume > FixedPoint2.Zero)
                gourd.Age += (float) Interval.TotalSeconds;
        }

        var cups = EntityQueryEnumerator<WGTakingCupComponent>();
        while (cups.MoveNext(out var uid, out var cup))
        {
            if (!CanShare(cup.Host, uid, out _))
                Spill(uid);
            else if (_timing.CurTime >= cup.Done)
                Finish(uid, cup.Host);
        }

        foreach (var circle in _circles.ToArray())
        {
            Watch(circle);
        }
    }

    #region The gourd

    private void OnGourdInit(Entity<WGSakeGourdComponent> ent, ref MapInitEvent args)
    {
        Keep(ent);
    }

    private void OnGourdChanged(Entity<WGSakeGourdComponent> ent, ref SolutionContainerChangedEvent args)
    {
        if (!_pouring && args.SolutionId == ent.Comp.Solution)
            Keep(ent);
    }

    /// <summary>Takes in what was poured into a gourd: fresh sake becomes the gourd's own, and makes it that much younger.</summary>
    private void Keep(Entity<WGSakeGourdComponent> ent)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var solution, out var drink))
            return;

        var fresh = drink.GetTotalPrototypeQuantity(ent.Comp.Fresh);
        if (fresh > FixedPoint2.Zero)
        {
            _pouring = true;
            try
            {
                _solutions.RemoveReagent(solution.Value, ent.Comp.Fresh, fresh);
                _solutions.TryAddReagent(solution.Value, ent.Comp.Kept, fresh);
            }
            finally
            {
                _pouring = false;
            }
        }

        var volume = drink.Volume;
        if (volume <= FixedPoint2.Zero)
            ent.Comp.Age = 0f;
        else if (volume > ent.Comp.Volume)
            ent.Comp.Age *= ent.Comp.Volume.Float() / volume.Float();

        ent.Comp.Volume = volume;
    }

    /// <summary>How far the sake in a gourd has come, from 0 for young to one for each stage.</summary>
    public int Stage(WGSakeGourdComponent gourd)
    {
        return gourd.Stages.Count(age => gourd.Age >= age);
    }

    private void OnGourdExamined(Entity<WGSakeGourdComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && ent.Comp.Volume > FixedPoint2.Zero)
            args.PushMarkup(Loc.GetString($"wg-oni-gourd-stage-{Stage(ent.Comp)}"));
    }

    /// <summary>The gourd in someone's hands that still holds a cup, if any.</summary>
    private Entity<WGSakeGourdComponent>? HeldGourd(EntityUid uid)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (TryComp<WGSakeGourdComponent>(held, out var gourd) && gourd.Volume >= gourd.Cup)
                return (held, gourd);
        }

        return null;
    }

    #endregion

    #region Pouring

    private void OnGetVerbs(Entity<WGSakeHostComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var guest = args.Target;
        if (!args.CanInteract || !args.CanAccess || guest == ent.Owner || !HasComp<HumanoidAppearanceComponent>(guest) || HeldGourd(ent) == null)
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryOffer(ent, guest),
            Text = Loc.GetString("wg-oni-gourd-verb"),
            Message = Loc.GetString("wg-oni-gourd-verb-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Offers someone a cup. Whatever keeps them from taking it is not told.</summary>
    public bool TryOffer(Entity<WGSakeHostComponent> ent, EntityUid guest)
    {
        if (!_strength.CanKeep(ent) || HeldGourd(ent) == null || _combat.IsInCombatMode(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-gourd-cannot"), ent, ent);
            return false;
        }

        if (Guests(ent) >= ent.Comp.MaxGuests)
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-gourd-full"), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-oni-gourd-offered", ("target", Identity.Entity(guest, EntityManager))), ent, ent);
        if (!_ask.TryAsk(ent, guest, ent.Comp.Offer, ent.Comp.OfferTime))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-oni-gourd-offer", ("user", Identity.Entity(ent, EntityManager))), ent, guest);
        return true;
    }

    private void OnAccepted(Entity<WGSakeHostComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Offer)
            return;

        if (!TryPour(ent, args.Asked))
            _popup.PopupEntity(Loc.GetString("wg-oni-gourd-too-late"), args.Asked, args.Asked);
    }

    /// <summary>Pours someone a cup, which they drink together over the next minute.</summary>
    public bool TryPour(Entity<WGSakeHostComponent> ent, EntityUid guest)
    {
        if (Guests(ent) >= ent.Comp.MaxGuests || HasComp<WGTakingCupComponent>(guest) || !CanShare(ent, guest, out _))
            return false;

        var cup = AddComp<WGTakingCupComponent>(guest);
        cup.Host = ent;
        cup.Done = _timing.CurTime + ent.Comp.ShareTime;
        _popup.PopupEntity(Loc.GetString("wg-oni-gourd-start", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(guest, EntityManager))), guest);
        return true;
    }

    /// <summary>Those who drink with a host now or did lately, without the host.</summary>
    private int Guests(EntityUid host)
    {
        var count = _circles.Where(circle => circle.Host == host).Sum(circle => circle.Members.Count(member => member.Body != host));
        var cups = EntityQueryEnumerator<WGTakingCupComponent>();
        while (cups.MoveNext(out var uid, out var cup))
        {
            if (cup.Host == host && !_circles.Any(circle => circle.Host == host && circle.Members.Any(member => member.Body == uid)))
                count++;
        }

        return count;
    }

    /// <summary>Whether two can sit and drink together now: awake, close, at peace, with a cup's worth in the gourd.</summary>
    private bool CanShare(EntityUid host, EntityUid guest, out Entity<WGSakeGourdComponent> gourd)
    {
        gourd = default;
        if (TerminatingOrDeleted(host) || !TryComp<WGSakeHostComponent>(host, out var comp) || HeldGourd(host) is not { } held)
            return false;

        gourd = held;
        return _strength.CanKeep(host) && _strength.CanKeep(guest) && !_combat.IsInCombatMode(host) && !_combat.IsInCombatMode(guest)
               && _interaction.InRangeUnobstructed(host, guest, comp.Range);
    }

    private void OnHostHit(Entity<WGSakeHostComponent> ent, ref WolfmedBodyHitEvent args)
    {
        var cups = EntityQueryEnumerator<WGTakingCupComponent>();
        while (cups.MoveNext(out var uid, out var cup))
        {
            if (cup.Host == ent.Owner)
                Spill(uid);
        }
    }

    private void OnGuestHit(Entity<WGTakingCupComponent> ent, ref WolfmedBodyHitEvent args)
    {
        Spill(ent);
    }

    private void Spill(EntityUid guest)
    {
        if (RemComp<WGTakingCupComponent>(guest))
            _popup.PopupEntity(Loc.GetString("wg-oni-gourd-spilled"), guest, guest);
    }

    private void Finish(EntityUid guest, EntityUid host)
    {
        if (!CanShare(host, guest, out var gourd) || !TryComp<WGSakeHostComponent>(host, out var comp))
        {
            Spill(guest);
            return;
        }

        RemComp<WGTakingCupComponent>(guest);
        Drink(gourd, guest);
        var comfort = gourd.Comp.Comfort + gourd.Comp.StageComfort * Stage(gourd.Comp);
        _meals.AddComfort(guest, comfort);
        _meals.AddComfort(host, comfort);
        Join(host, guest, comp.BondTime);
        _popup.PopupEntity(Loc.GetString("wg-oni-gourd-done", ("user", Identity.Entity(host, EntityManager)), ("target", Identity.Entity(guest, EntityManager))),
            guest, PopupType.Medium);
    }

    /// <summary>Takes a cup out of the gourd and into someone who can drink it. For anyone else it is only a gesture.</summary>
    private void Drink(Entity<WGSakeGourdComponent> gourd, EntityUid guest)
    {
        if (!_solutions.TryGetSolution(gourd.Owner, gourd.Comp.Solution, out var solution, out _))
            return;

        var cup = _solutions.SplitSolution(solution.Value, gourd.Comp.Cup);
        var mouth = new IngestionAttemptEvent();
        RaiseLocalEvent(guest, mouth);
        if (mouth.Cancelled || !_body.TryGetBodyOrganEntityComps<StomachComponent>(guest, out var stomachs))
            return;

        foreach (var stomach in stomachs)
        {
            if (_stomach.TryTransferSolution(stomach.Owner, cup, stomach.Comp1))
                return;
        }
    }

    #endregion

    #region Those who drank together

    /// <summary>Brings two into one circle, each by the player in the body now.</summary>
    public void Join(EntityUid host, EntityUid guest, TimeSpan time)
    {
        if (UserOf(host) is not { } hostUser || UserOf(guest) is not { } guestUser)
            return;

        var circle = _circles.FirstOrDefault(circle => circle.Host == host);
        if (circle == null)
        {
            circle = new WGSakeCircle(host);
            _circles.Add(circle);
        }

        Enter(circle, host, hostUser, time);
        Enter(circle, guest, guestUser, time);
        Refresh(circle);
    }

    private void Enter(WGSakeCircle circle, EntityUid body, NetUserId user, TimeSpan time)
    {
        var drank = EnsureComp<WGDrankTogetherComponent>(body);
        if (drank.Circle is { } old && old != circle)
            Leave(old, body);

        drank = EnsureComp<WGDrankTogetherComponent>(body);
        drank.Circle = circle;
        if (!HasComp<WGDownedFriendSenseComponent>(body))
        {
            EnsureComp<WGDownedFriendSenseComponent>(body);
            drank.OwnSense = true;
        }

        circle.Members.RemoveAll(member => member.Body == body);
        circle.Members.Add(new WGSakeMember { Body = body, User = user, Until = _timing.CurTime + time, Down = _downed.IsDowned(body) });
    }

    /// <summary>Lets go of those whose time is up or whose player is gone, and tells the rest when someone goes down.</summary>
    private void Watch(WGSakeCircle circle)
    {
        foreach (var member in circle.Members.ToArray())
        {
            if (TerminatingOrDeleted(member.Body) || _timing.CurTime >= member.Until || UserOf(member.Body) != member.User)
            {
                Leave(circle, member.Body);
                continue;
            }

            var down = _downed.IsDowned(member.Body);
            if (down && !member.Down)
            {
                foreach (var other in circle.Members)
                {
                    if (other != member && !TerminatingOrDeleted(other.Body))
                        _popup.PopupEntity(Loc.GetString("wg-oni-gourd-fell"), other.Body, other.Body, PopupType.LargeCaution);
                }
            }

            member.Down = down;
        }

        if (circle.Members.Count > 1)
        {
            Refresh(circle);
            return;
        }

        foreach (var last in circle.Members.ToArray())
        {
            Leave(circle, last.Body);
        }

        _circles.Remove(circle);
    }

    /// <summary>Has everyone feel for the others, on top of whoever else they feel for.</summary>
    private void Refresh(WGSakeCircle circle)
    {
        foreach (var member in circle.Members)
        {
            if (!TryComp<WGDownedFriendSenseComponent>(member.Body, out var sense) || !TryComp<WGDrankTogetherComponent>(member.Body, out var drank))
                continue;

            var friends = new Dictionary<EntityUid, NetUserId>(sense.Friends);
            var changed = false;
            foreach (var other in circle.Members)
            {
                if (other == member || !friends.TryAdd(other.Body, other.User))
                    continue;

                drank.Felt.Add(other.Body);
                changed = true;
            }

            if (changed)
                _downed.SetFriends((member.Body, sense), friends);
        }
    }

    /// <summary>Takes someone out of the circle, and out of everyone's senses.</summary>
    private void Leave(WGSakeCircle circle, EntityUid body)
    {
        circle.Members.RemoveAll(member => member.Body == body);
        foreach (var member in circle.Members)
        {
            Unfeel(member.Body, body);
            if (!TerminatingOrDeleted(body))
                Unfeel(body, member.Body);
        }

        if (TerminatingOrDeleted(body) || !TryComp<WGDrankTogetherComponent>(body, out var drank) || drank.Circle != circle)
            return;

        if (drank.OwnSense)
        {
            // Emptied first, which takes its arrow off the screen.
            if (TryComp<WGDownedFriendSenseComponent>(body, out var sense))
                _downed.SetFriends((body, sense), new Dictionary<EntityUid, NetUserId>());

            RemComp<WGDownedFriendSenseComponent>(body);
        }

        RemComp<WGDrankTogetherComponent>(body);
    }

    private void Unfeel(EntityUid body, EntityUid friend)
    {
        if (!TryComp<WGDrankTogetherComponent>(body, out var drank) || !drank.Felt.Remove(friend)
            || !TryComp<WGDownedFriendSenseComponent>(body, out var sense))
            return;

        var friends = new Dictionary<EntityUid, NetUserId>(sense.Friends);
        if (friends.Remove(friend))
            _downed.SetFriends((body, sense), friends);
    }

    private NetUserId? UserOf(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    /// <summary>Anyone can take their word back at any time.</summary>
    private void OnMemberVerbs(Entity<WGDrankTogetherComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || ent.Comp.Circle is not { } circle)
            return;

        args.Verbs.Add(new Verb
        {
            Act = () =>
            {
                Leave(circle, ent);
                _popup.PopupEntity(Loc.GetString("wg-oni-gourd-left"), ent, ent);
            },
            Text = Loc.GetString("wg-oni-gourd-verb-leave"),
            Icon = VerbIcon,
        });
    }

    #endregion
}
