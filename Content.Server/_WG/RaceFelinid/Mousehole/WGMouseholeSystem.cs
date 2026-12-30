using Content.Server._WG.Headshot;
using Content.Server.Abilities.Felinid;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Ghost.Roles.Components;
using Content.Server.StationEvents.Components;
using Content.Shared._WG.RaceFelinid;
using Content.Shared._WG.Stealth;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceFelinid.Mousehole;

/// <summary>
/// Waiting at a mousehole: sit still by a vent, a bin or a cavern's edge until something stirs, and grab it in time. What
/// comes out is always a new animal, so nobody's mouse, and no small person, is ever what gets caught.
/// </summary>
public sealed partial class WGMouseholeSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private HeadshotSystem _headshot = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGFelinidBodySystem _body = default!;

    /// <summary>How far a waiting Felinid can shift and still sit still, in tiles.</summary>
    private const float Fidget = 0.2f;

    private static readonly ProtoId<AlertPrototype> WaitAlert = "WGMouseholeWait";
    private static readonly ProtoId<AlertPrototype> GrabAlert = "WGMouseholeGrab";
    private static readonly SoundSpecifier Squeak = new SoundPathSpecifier("/Audio/Animals/mouse_squeak.ogg");

    private static readonly SpriteSpecifier WaitIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/ear-listen.svg.192dpi.png"));

    private static readonly SpriteSpecifier PawIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    /// <summary>Each player's last catch this round.</summary>
    private readonly Dictionary<NetUserId, WGLastCatch> _last = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _last.Clear());
        SubscribeLocalEvent<WGMouserComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGMouseholeComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<WGMousingComponent, WGMouseGrabAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGMousingComponent, DamageChangedEvent>(OnHurt);
        SubscribeLocalEvent<WGMousingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGFelinidCatchComponent, GetVerbsEvent<UtilityVerb>>(OnGetCatchVerbs);
        SubscribeLocalEvent<WGFelinidCatchComponent, PriceCalculationEvent>(OnPrice);
    }

    #region Waiting

    private void OnGetVerbs(Entity<WGMouserComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp<WGMouseholeComponent>(args.Target, out var comp))
            return;

        var hole = new Entity<WGMouseholeComponent>(args.Target, comp);
        var waiting = CompOrNull<WGMousingComponent>(ent)?.Hole == args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString(waiting ? "wg-felinid-mouse-verb-grab" : "wg-felinid-mouse-verb"),
            Message = waiting ? null : Loc.GetString("wg-felinid-mouse-verb-message"),
            Icon = waiting ? PawIcon : WaitIcon,
            Act = waiting ? () => TryGrab(ent) : () => TryWait(ent, hole),
        });
    }

    /// <summary>Sits down by a hole to wait, or says why not.</summary>
    public bool TryWait(Entity<WGMouserComponent> ent, Entity<WGMouseholeComponent> hole)
    {
        if (!_body.CanAct(ent))
            return false;

        if (Refusal(ent, hole) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        // Moving on to another hole starts the wait over.
        RemComp<WGMousingComponent>(ent);
        var wait = AddComp<WGMousingComponent>(ent);
        wait.Hole = hole;
        wait.At = _transform.GetMoverCoordinates(ent);
        wait.StirsAt = _timing.CurTime + _random.Next(ent.Comp.MinWait, ent.Comp.MaxWait);
        _alerts.ShowAlert(ent, WaitAlert);
        _popup.PopupEntity(Loc.GetString("wg-felinid-mouse-start", ("user", Identity.Entity(ent, EntityManager)), ("hole", hole.Owner)), ent);
        return true;
    }

    private string? Refusal(Entity<WGMouserComponent> ent, Entity<WGMouseholeComponent> hole)
    {
        if (!_interaction.InRangeUnobstructed(ent.Owner, hole.Owner, ent.Comp.Reach))
            return "wg-felinid-refuse-far";

        if (!_hands.TryGetEmptyHand(ent, out _))
            return "wg-felinid-mouse-hands";

        if (LastCatch(ent) is { } last)
        {
            if (!TerminatingOrDeleted(last.Prey) && !_mobState.IsDead(last.Prey))
                return "wg-felinid-mouse-one";

            if (_timing.CurTime < last.NextAt)
                return "wg-felinid-mouse-rest";
        }

        return _timing.CurTime < hole.Comp.EmptyUntil ? "wg-felinid-mouse-empty" : null;
    }

    /// <summary>What the player in a body caught last, or the body itself if there is no player.</summary>
    private WGLastCatch? LastCatch(Entity<WGMouserComponent> ent)
    {
        if (!TryComp<ActorComponent>(ent, out var actor))
            return ent.Comp.Last;

        return _last.TryGetValue(actor.PlayerSession.UserId, out var last) ? last : null;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMousingComponent, WGMouserComponent>();
        while (query.MoveNext(out var uid, out var wait, out var mouser))
        {
            if (!TryComp<WGMouseholeComponent>(wait.Hole, out var hole) || !_body.CanAct(uid, popup: false)
                || !_transform.InRange(Transform(uid).Coordinates, wait.At, Fidget)
                || !_interaction.InRangeUnobstructed(uid, wait.Hole, mouser.Reach + Fidget))
            {
                Stop(uid, "wg-felinid-mouse-stopped");
                continue;
            }

            if (wait.GoneAt is { } gone)
            {
                if (now >= gone)
                    Stop(uid, "wg-felinid-mouse-late");
                continue;
            }

            if (now < wait.StirsAt)
                continue;

            // Someone else waiting here was quicker.
            if (now < hole.EmptyUntil)
            {
                Stop(uid, "wg-felinid-mouse-empty");
                continue;
            }

            wait.GoneAt = now + mouser.Window;
            _alerts.ClearAlert(uid, WaitAlert);
            _alerts.ShowAlert(uid, GrabAlert, cooldown: (now, wait.GoneAt.Value));
            _audio.PlayEntity(Squeak, uid, uid);
            _popup.PopupEntity(Loc.GetString("wg-felinid-mouse-stirs"), uid, uid, PopupType.LargeCaution);
        }
    }

    private void Stop(EntityUid uid, string reason)
    {
        RemComp<WGMousingComponent>(uid);
        _popup.PopupEntity(Loc.GetString(reason), uid, uid);
    }

    private void OnShutdown(Entity<WGMousingComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _alerts.ClearAlert(ent, WaitAlert);
        _alerts.ClearAlert(ent, GrabAlert);
    }

    private void OnHurt(Entity<WGMousingComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            Stop(ent, "wg-felinid-mouse-stopped");
    }

    #endregion

    #region Grabbing

    private void OnInteractHand(Entity<WGMouseholeComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || CompOrNull<WGMousingComponent>(args.User)?.Hole != ent.Owner
            || !TryComp<WGMouserComponent>(args.User, out var mouser))
            return;

        args.Handled = true;
        TryGrab((args.User, mouser));
    }

    private void OnAlert(Entity<WGMousingComponent> ent, ref WGMouseGrabAlertEvent args)
    {
        if (args.Handled || !TryComp<WGMouserComponent>(ent, out var mouser))
            return;

        args.Handled = true;
        TryGrab((ent, mouser));
    }

    /// <summary>Grabs into the hole. Too early scares off whatever was coming.</summary>
    public bool TryGrab(Entity<WGMouserComponent> ent)
    {
        if (!TryComp<WGMousingComponent>(ent, out var wait) || !TryComp<WGMouseholeComponent>(wait.Hole, out var comp))
            return false;

        var hole = new Entity<WGMouseholeComponent>(wait.Hole, comp);
        var refusal = wait.GoneAt is not { } gone ? "wg-felinid-mouse-early"
            : _timing.CurTime >= gone ? "wg-felinid-mouse-late"
            : _body.CanAct(ent, popup: false) ? Refusal(ent, hole)
            : "wg-felinid-mouse-stopped";
        if (refusal != null || ent.Comp.Prey.Count == 0)
        {
            Stop(ent, refusal ?? "wg-felinid-mouse-late");
            return false;
        }

        RemComp<WGMousingComponent>(ent);
        hole.Comp.EmptyUntil = _timing.CurTime + ent.Comp.Refill;
        var prey = Catch(ent);
        _popup.PopupEntity(Loc.GetString("wg-felinid-mouse-caught", ("user", Identity.Entity(ent, EntityManager)), ("prey", prey)), ent, PopupType.Medium);
        return true;
    }

    private EntityUid Catch(Entity<WGMouserComponent> ent)
    {
        var prey = SpawnAtPosition(_random.Pick(ent.Comp.Prey), Transform(ent).Coordinates);
        EnsureComp<WGFelinidCatchComponent>(prey).Catcher = ent;
        var last = new WGLastCatch(prey, _timing.CurTime + ent.Comp.Rest);
        if (TryComp<ActorComponent>(ent, out var actor))
            _last[actor.PlayerSession.UserId] = last;
        else
            ent.Comp.Last = last;

        // Whole, it is food. There is no meat, no juice and no money in it.
        RemComp<ButcherableComponent>(prey);
        RemComp<ExtractableComponent>(prey);
        RemComp<PirateBountyItemComponent>(prey);
        // No player is offered to be it, as a ghost role or by a station event.
        RemComp<GhostTakeoverAvailableComponent>(prey);
        RemComp<GhostRoleComponent>(prey);
        RemComp<SentienceTargetComponent>(prey);
        RemComp<MobPriceComponent>(prey);
        // Before it is in hand, where a Felinid gets the action to eat it.
        EnsureComp<FelinidFoodComponent>(prey);

        _hands.PickupOrDrop(ent, prey);
        return prey;
    }

    private void OnPrice(Entity<WGFelinidCatchComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    #endregion

    #region Presents

    private void OnGetCatchVerbs(Entity<WGFelinidCatchComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || !args.CanAccess || args.User != ent.Comp.Catcher || ent.Comp.Given || target == args.User
            || !HasComp<HumanoidAppearanceComponent>(target))
            return;

        args.Verbs.Add(new UtilityVerb
        {
            Text = Loc.GetString("wg-felinid-present-verb"),
            Icon = PawIcon,
            Act = () => TryGive(ent, target),
        });
    }

    /// <summary>Leaves a catch at someone's feet, for everyone near to see. Each catch is a present once.</summary>
    public bool TryGive(Entity<WGFelinidCatchComponent> prey, EntityUid target)
    {
        var giver = prey.Comp.Catcher;
        if (prey.Comp.Given || TerminatingOrDeleted(giver) || !_body.CanAct(giver) || !_hands.IsHolding(giver, prey.Owner))
            return false;

        // Chat would tell everyone near where someone cloaked stands.
        var refusal = _cloaks.IsCloaked(target) ? "wg-felinid-present-refuse"
            : !_interaction.InRangeUnobstructed(giver, target) ? "wg-felinid-refuse-far"
            : null;
        if (refusal != null)
        {
            _popup.PopupEntity(Loc.GetString(refusal), giver, giver);
            return false;
        }

        if (!_hands.TryDrop(giver, prey.Owner, _transform.GetMoverCoordinates(target)))
            return false;

        prey.Comp.Given = true;
        _chat.TrySendInGameICMessage(giver,
            _headshot.IsFaceVisible(target)
                ? Loc.GetString("wg-felinid-present", ("prey", prey.Owner), ("target", Identity.Entity(target, EntityManager)))
                : Loc.GetString("wg-felinid-present-someone", ("prey", prey.Owner)),
            InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        return true;
    }

    #endregion
}
