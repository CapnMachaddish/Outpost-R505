using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server.Hands.Systems;
using Content.Server.Inventory;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.RaceShadekin.DarkHand;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceShadekin.DarkHand;

/// <summary>
/// Leads one person who agreed through the dark. It is an ordinary pull underneath, with the guest's hand taken as well,
/// so everything that ends a pull ends it. The guest sees only while the hands hold and the leader stands in darkness.
/// </summary>
public sealed partial class WGDarkHandSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedNightVisionSystem _nightVision = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VirtualItemSystem _virtualItems = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGShadekinShadeSystem _shade = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.25);

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/eye-low-vision.svg.192dpi.png"));

    private readonly HashSet<EntityUid> _leaders = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDarkHandComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGDarkHandComponent, WGAskAcceptedEvent>(OnAccepted);

        SubscribeLocalEvent<WGDarkLeaderComponent, PullStoppedMessage>(OnPullStopped);
        SubscribeLocalEvent<WGDarkLeaderComponent, DamageChangedEvent>(OnLeaderHurt);
        SubscribeLocalEvent<WGDarkLeaderComponent, ComponentShutdown>(OnLeaderShutdown);

        SubscribeLocalEvent<WGDarkGuestComponent, VirtualItemDeletedEvent>(OnGuestLetGo);
        SubscribeLocalEvent<WGDarkGuestComponent, DamageChangedEvent>(OnGuestHurt);
        // Ahead of the item being knocked out, so a shove takes the hand first and then does what it always does.
        SubscribeLocalEvent<WGDarkGuestComponent, DisarmedEvent>(OnGuestShoved, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGDarkGuestComponent, ComponentShutdown>(OnGuestShutdown);
    }

    /// <summary>Parts the hands in the light or over a weapon, and follows what the leader sees.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_leaders.Count == 0 || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        foreach (var uid in _leaders.ToArray())
        {
            if (!TryComp<WGDarkLeaderComponent>(uid, out var leader) || !TryComp<WGDarkHandComponent>(uid, out var hand)
                || !TryComp<WGDarkGuestComponent>(leader.Guest, out var guest))
            {
                _leaders.Remove(uid);
                RemComp<WGDarkLeaderComponent>(uid);
                continue;
            }

            var light = CompOrNull<ShadekinComponent>(uid)?.CurrentState ?? ShadekinState.Extreme;
            if (light > ShadekinState.Low)
                Part((uid, leader), "wg-dark-hand-end-light");
            else if (Armed(uid, hand) || Armed(leader.Guest, hand))
                Part((uid, leader), "wg-dark-hand-end-weapon");
            else if (!_mobState.IsAlive(leader.Guest) || _standing.IsDown(leader.Guest) || !Exists(guest.Held))
                Part((uid, leader), "wg-dark-hand-end-apart");
            else if (guest.Sight is { } sight && CompOrNull<NightVisionComponent>(leader.Guest) == sight)
                _nightVision.SetEnabled((leader.Guest, sight), Sees(uid));
        }
    }

    private void OnGetVerbs(Entity<WGDarkHandComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || !args.CanAccess || target == args.User || !HasComp<MobStateComponent>(target) || !HasComp<HandsComponent>(target))
            return;

        if (TryComp<WGDarkLeaderComponent>(ent, out var leader))
        {
            if (leader.Guest != target)
                return;

            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString("wg-dark-hand-verb-let-go"),
                Icon = Icon,
                Act = () => Part((ent.Owner, leader), "wg-dark-hand-end-apart"),
            });
            return;
        }

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-dark-hand-verb"),
            Message = Loc.GetString("wg-dark-hand-verb-desc"),
            Icon = Icon,
            Act = () => TryOffer(ent, target),
        });
    }

    /// <summary>Holds out a hand. The other person has a while to take it.</summary>
    public bool TryOffer(Entity<WGDarkHandComponent> ent, EntityUid guest)
    {
        if (Refusal(ent, guest) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason, ("guest", Identity.Entity(guest, EntityManager))), ent, ent);
            return false;
        }

        if (!_ask.TryAsk(ent, guest, ent.Comp.Alert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-dark-hand-asked", ("guest", Identity.Entity(guest, EntityManager))), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-dark-hand-offer-self", ("guest", Identity.Entity(guest, EntityManager))), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-dark-hand-offer-guest", ("leader", Identity.Entity(ent, EntityManager))), ent, guest);
        return true;
    }

    private void OnAccepted(Entity<WGDarkHandComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert)
            return;

        var reason = Refusal(ent, args.Asked) ?? (Take(ent, args.Asked) ? null : "wg-dark-hand-cannot");
        if (reason != null)
        {
            _popup.PopupEntity(Loc.GetString(reason, ("guest", Identity.Entity(args.Asked, EntityManager))), ent, ent);
            _popup.PopupEntity(Loc.GetString("wg-dark-hand-cannot-guest", ("leader", Identity.Entity(ent, EntityManager))), ent, args.Asked);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-dark-hand-start-self", ("guest", Identity.Entity(args.Asked, EntityManager))), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-dark-hand-start-guest", ("leader", Identity.Entity(ent, EntityManager))), ent, args.Asked);
    }

    /// <summary>Why these two can't hold hands now, as a text ID, or null if they can.</summary>
    private string? Refusal(Entity<WGDarkHandComponent> ent, EntityUid guest)
    {
        if (HasComp<WGDarkLeaderComponent>(ent) || HasComp<WGDarkGuestComponent>(ent))
            return "wg-dark-hand-busy";

        if (HasComp<WGDarkGuestComponent>(guest) || HasComp<WGDarkLeaderComponent>(guest) || _pulling.IsPulled(guest))
            return "wg-dark-hand-taken";

        if (_shade.EyesCovered(ent))
            return "wg-dark-hand-hooded";

        if (!Sees(ent))
            return "wg-dark-hand-lit";

        if (!_interaction.InRangeUnobstructed(ent.Owner, guest, ent.Comp.Range))
            return "wg-dark-hand-far";

        if (Armed(ent, ent.Comp) || Armed(guest, ent.Comp))
            return "wg-dark-hand-weapon";

        if (!_hands.TryGetEmptyHand(ent, out _) || !_hands.TryGetEmptyHand(guest, out _))
            return "wg-dark-hand-no-hand";

        if (!_blocker.CanInteract(ent, guest) || _standing.IsDown(ent) || !_mobState.IsAlive(guest) || _standing.IsDown(guest)
            || CompOrNull<BuckleComponent>(guest)?.Buckled == true)
            return "wg-dark-hand-cannot";

        return null;
    }

    private bool Take(Entity<WGDarkHandComponent> ent, EntityUid guest)
    {
        // The guest's hand is taken first: a pull that can't have it isn't started.
        if (!_virtualItems.TrySpawnVirtualItemInHand(ent, guest, out var held))
            return false;

        if (!_pulling.TryStartPull(ent, guest))
        {
            _virtualItems.DeleteInHandsMatching(guest, ent);
            return false;
        }

        var led = EnsureComp<WGDarkGuestComponent>(guest);
        led.Leader = ent;
        led.Held = held.Value;

        // Goggles, implants and races that see in the dark keep what they have.
        if (!HasComp<NightVisionComponent>(guest))
        {
            var sight = new NightVisionComponent
            {
                Enabled = true,
                Prioritized = false,
                LightingColor = Color.White.WithAlpha(ent.Comp.GuestSight),
            };
            AddComp(guest, sight);
            led.Sight = sight;
        }

        var leader = EnsureComp<WGDarkLeaderComponent>(ent);
        leader.Guest = guest;
        Dirty(ent, leader);
        _leaders.Add(ent);
        _speed.RefreshMovementSpeedModifiers(ent);
        return true;
    }

    /// <summary>Whether the leader sees in the dark right now: what it doesn't see, it can't share.</summary>
    private bool Sees(EntityUid leader)
    {
        return TryComp<ShadekinComponent>(leader, out var shadekin) && shadekin.CurrentState == ShadekinState.Dark && !_shade.EyesCovered(leader);
    }

    private bool Armed(EntityUid uid, WGDarkHandComponent hand)
    {
        return _combat.IsInCombatMode(uid) || _hands.EnumerateHeld(uid).Any(held => HasComp<GunComponent>(held)
            || TryComp<MeleeWeaponComponent>(held, out var melee) && melee.Damage.GetTotal() >= hand.WeaponDamage);
    }

    /// <summary>Parts the hands and tells both why. Taking the component off does the rest.</summary>
    private void Part(Entity<WGDarkLeaderComponent> leader, string reason)
    {
        if (leader.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        _popup.PopupEntity(Loc.GetString(reason), leader, leader);
        if (!TerminatingOrDeleted(leader.Comp.Guest))
            _popup.PopupEntity(Loc.GetString(reason), leader.Comp.Guest, leader.Comp.Guest);

        RemComp<WGDarkLeaderComponent>(leader);
    }

    private void PartFrom(Entity<WGDarkGuestComponent> guest, string reason)
    {
        if (guest.Comp.LifeStage <= ComponentLifeStage.Running && TryComp<WGDarkLeaderComponent>(guest.Comp.Leader, out var leader)
            && leader.Guest == guest.Owner)
            Part((guest.Comp.Leader, leader), reason);
    }

    private void OnPullStopped(Entity<WGDarkLeaderComponent> ent, ref PullStoppedMessage args)
    {
        if (args.PullerUid == ent.Owner && args.PulledUid == ent.Comp.Guest)
            Part(ent, "wg-dark-hand-end-apart");
    }

    private void OnGuestLetGo(Entity<WGDarkGuestComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.User == ent.Owner && args.BlockingEntity == ent.Comp.Leader)
            PartFrom(ent, "wg-dark-hand-end-apart");
    }

    private void OnGuestShoved(Entity<WGDarkGuestComponent> ent, ref DisarmedEvent args)
    {
        PartFrom(ent, "wg-dark-hand-end-apart");
    }

    private void OnLeaderHurt(Entity<WGDarkLeaderComponent> ent, ref DamageChangedEvent args)
    {
        if (IsHit(ent, args))
            Part(ent, "wg-dark-hand-end-hit");
    }

    private void OnGuestHurt(Entity<WGDarkGuestComponent> ent, ref DamageChangedEvent args)
    {
        if (IsHit(ent, args))
            PartFrom(ent, "wg-dark-hand-end-hit");
    }

    /// <summary>Whether someone or something struck the body, rather than an old wound or the air taking its toll.</summary>
    private static bool IsHit(EntityUid uid, DamageChangedEvent args)
    {
        return args.DamageIncreased && args.Origin is { } origin && origin != uid;
    }

    private void OnLeaderShutdown(Entity<WGDarkLeaderComponent> ent, ref ComponentShutdown args)
    {
        _leaders.Remove(ent);
        var guest = ent.Comp.Guest;
        if (TryComp<WGDarkGuestComponent>(guest, out var led) && led.Leader == ent.Owner && led.LifeStage <= ComponentLifeStage.Running)
            RemComp<WGDarkGuestComponent>(guest);

        if (TryComp<PullableComponent>(guest, out var pullable) && pullable.Puller == ent.Owner)
            _pulling.TryStopPull(guest, pullable);

        if (!TerminatingOrDeleted(ent))
            _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnGuestShutdown(Entity<WGDarkGuestComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
        {
            if (ent.Comp.Sight is { } sight && CompOrNull<NightVisionComponent>(ent) == sight)
                RemComp<NightVisionComponent>(ent);

            _virtualItems.DeleteInHandsMatching(ent, ent.Comp.Leader);
        }

        if (TryComp<WGDarkLeaderComponent>(ent.Comp.Leader, out var leader) && leader.Guest == ent.Owner
            && leader.LifeStage <= ComponentLifeStage.Running)
            RemComp<WGDarkLeaderComponent>(ent.Comp.Leader);
    }
}
