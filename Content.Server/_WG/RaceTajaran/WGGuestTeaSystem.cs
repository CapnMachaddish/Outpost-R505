using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server._WG.Headshot;
using Content.Shared._WG.ExtraInteractions;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceTajaran;

/// <summary>
/// Guest tea: a cup of caravan tea held out to someone, taken by hand and drunk, makes them the pourer's guest. Both
/// gain comfort, and other hosts can tell a guest for the rest of the round.
/// </summary>
public sealed partial class WGGuestTeaSystem : EntitySystem
{
    [Dependency] private HeadshotSystem _faces = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMealSystem _meals = default!;

    /// <summary>How far a host may have gone, in tiles, before the guest drinks alone.</summary>
    private const float Company = 10f;

    /// <summary>The most hosts named on a guest.</summary>
    private const int NamedHosts = 3;

    /// <summary>When each player can have their next guest, whichever body they are in.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _nextGuest = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTeaHostComponent, WGOfferedItemTakenEvent>(OnCupTaken);
        SubscribeLocalEvent<WGTeaInvitedComponent, WGDrankEvent>(OnDrank);
        SubscribeLocalEvent<WGTeaGuestComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _nextGuest.Clear());
    }

    private void OnCupTaken(Entity<WGTeaHostComponent> ent, ref WGOfferedItemTakenEvent args)
    {
        if (!TryComp<DrinkComponent>(args.Item, out var drink)
            || !_solutions.TryGetSolution(args.Item, drink.Solution, out _, out var solution)
            || solution.GetTotalPrototypeQuantity(ent.Comp.Tea.Id) <= FixedPoint2.Zero
            || !_mobState.IsAlive(args.Taker) || IsGuestOf(args.Taker, ent))
            return;

        var wait = NextGuest(ent) - _timing.CurTime;
        if (wait > TimeSpan.Zero)
        {
            _popup.PopupEntity(Loc.GetString("wg-guest-tea-too-soon", ("minutes", (int) Math.Ceiling(wait.TotalMinutes))), ent, ent);
            return;
        }

        var invited = EnsureComp<WGTeaInvitedComponent>(args.Taker);
        invited.Host = ent;
        invited.Cup = args.Item;
        invited.Until = _timing.CurTime + ent.Comp.CupStaysWarm;
        _popup.PopupEntity(Loc.GetString("wg-guest-tea-invited", ("host", Identity.Entity(ent, EntityManager))), args.Taker, args.Taker);
    }

    private void OnDrank(Entity<WGTeaInvitedComponent> ent, ref WGDrankEvent args)
    {
        if (args.Drink != ent.Comp.Cup || !_hands.IsHolding(ent.Owner, args.Drink))
            return;

        var host = ent.Comp.Host;
        if (_timing.CurTime > ent.Comp.Until || TerminatingOrDeleted(host) || !TryComp<WGTeaHostComponent>(host, out var pourer))
        {
            RemCompDeferred(ent, ent.Comp);
            return;
        }

        // Someone else became the guest first, the host is out of the room, or this isn't the tea any more.
        if (args.Drunk.GetTotalPrototypeQuantity(pourer.Tea.Id) <= FixedPoint2.Zero
            || NextGuest((host, pourer)) > _timing.CurTime
            || !_mobState.IsAlive(host)
            || !_transform.InRange(Transform(ent).Coordinates, Transform(host).Coordinates, Company))
            return;

        RemCompDeferred(ent, ent.Comp);
        SetNextGuest((host, pourer));

        var guest = EnsureComp<WGTeaGuestComponent>(ent);
        guest.Hosts.Add((host, Identity.Name(host, EntityManager)));
        _meals.ShareGuestTea(host, ent);
        _popup.PopupEntity(Loc.GetString("wg-guest-tea-guest", ("host", Identity.Entity(host, EntityManager))), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-guest-tea-host", ("guest", Identity.Entity(ent, EntityManager))), ent, host);
    }

    /// <summary>Another host tells a guest at a close look. A covered face gives nothing away.</summary>
    private void OnExamined(Entity<WGTeaGuestComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !HasComp<WGTeaHostComponent>(args.Examiner) || !_faces.IsFaceVisible(ent))
            return;

        var names = ent.Comp.Hosts.TakeLast(NamedHosts).Select(host => FormattedMessage.EscapeText(host.Name));
        args.PushMarkup(Loc.GetString("wg-guest-tea-examine", ("target", Identity.Entity(ent, EntityManager)),
            ("hosts", string.Join(", ", names))));
    }

    /// <summary>Whether someone has drunk with a host already this round.</summary>
    public bool IsGuestOf(EntityUid guest, EntityUid host)
    {
        return TryComp<WGTeaGuestComponent>(guest, out var comp) && comp.Hosts.Any(entry => entry.Host == host);
    }

    /// <summary>The later of the body's wait and its player's, so that leaving a body or taking another shortens neither.</summary>
    private TimeSpan NextGuest(Entity<WGTeaHostComponent> host)
    {
        return _player.TryGetSessionByEntity(host, out var session)
               && _nextGuest.GetValueOrDefault(session.UserId) is var next && next > host.Comp.NextGuest
            ? next
            : host.Comp.NextGuest;
    }

    private void SetNextGuest(Entity<WGTeaHostComponent> host)
    {
        var next = _timing.CurTime + host.Comp.GuestEvery;
        host.Comp.NextGuest = next;
        if (_player.TryGetSessionByEntity(host, out var session))
            _nextGuest[session.UserId] = next;
    }
}