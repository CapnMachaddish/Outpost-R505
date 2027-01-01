using Content.Server._WG.CharacterSize;
using Content.Server._WG.PlayerAsk;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RaceResomi.ShoulderSeat;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceResomi.ShoulderSeat;

/// <summary>
/// A seat on someone's shoulder, over the ride system of CharacterSize: who may carry, asking them for it, and the fall
/// that takes both down. The carrier can offer one as for any other ride.
/// </summary>
public sealed partial class WGShoulderPerchSystem : EntitySystem
{
    [Dependency] private CharacterSizeSystem _rides = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGShoulderPerchRulesSystem _rules = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/arrow-up.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderPerchComponent, WGRideSupportEvent>(OnSupport);
        SubscribeLocalEvent<WGShoulderPerchComponent, WGRideFellEvent>(OnFell);
        SubscribeLocalEvent<WGShoulderPerchComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGShoulderPerchComponent, WGAskAcceptedEvent>(OnAccepted);
    }

    /// <summary>Its own weight is what counts, not how tall it is for its race.</summary>
    private void OnSupport(Entity<WGShoulderPerchComponent> ent, ref WGRideSupportEvent args)
    {
        args.Height = 0f;
        args.Mass = ent.Comp.MassRatio;
        // A helmet stops a climb up. One that goes up while the rider is there leaves them seated.
        var seated = TryComp<WGShoulderRideComponent>(args.Carrier, out var ride) && ride.Rider == ent.Owner;
        args.Refused |= !seated && HelmetInTheWay(ent, args.Carrier);
    }

    private bool HelmetInTheWay(Entity<WGShoulderPerchComponent> ent, EntityUid carrier)
    {
        return _inventory.TryGetSlotEntity(carrier, "head", out var hat) && _whitelist.IsWhitelistPass(ent.Comp.BlockedHeadwear, hat.Value);
    }

    /// <summary>The one still standing goes down with the other.</summary>
    private void OnFell(Entity<WGShoulderPerchComponent> ent, ref WGRideFellEvent args)
    {
        Drop(ent, ent.Comp.FallTime);
        Drop(args.Carrier, ent.Comp.FallTime);
    }

    private void Drop(EntityUid uid, TimeSpan time)
    {
        if (TerminatingOrDeleted(uid) || _standing.IsDown(uid))
            return;

        _stun.TryKnockdown(uid, time, true);
        _popup.PopupEntity(Loc.GetString("wg-resomi-seat-fall"), uid, uid, PopupType.MediumCaution);
    }

    private void OnGetVerbs(Entity<WGShoulderPerchComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !HasComp<HumanoidAppearanceComponent>(args.Target)
            || _rules.IsPerched(ent, out _))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryAsk(ent, target),
            Text = Loc.GetString("wg-resomi-seat-verb"),
            Message = Loc.GetString("wg-resomi-seat-verb-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Asks someone for a seat on their shoulder, or tells the asker why there is none.</summary>
    public bool TryAsk(Entity<WGShoulderPerchComponent> ent, EntityUid carrier)
    {
        var name = Identity.Entity(carrier, EntityManager);
        if (!CanSit(ent, carrier))
            return false;

        if (!_ask.TryAsk(ent, carrier, ent.Comp.AskAlert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-resomi-seat-asked", ("carrier", name)), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-resomi-seat-ask-self", ("carrier", name)), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-resomi-seat-ask", ("rider", Identity.Entity(ent, EntityManager))), ent, carrier, PopupType.Medium);
        return true;
    }

    private void OnAccepted(Entity<WGShoulderPerchComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.AskAlert)
            return;

        if (!CanSit(ent, args.Asked) || !_rides.TryStartRide(args.Asked, ent))
            _popup.PopupEntity(Loc.GetString("wg-resomi-seat-not-now-carrier"), args.Asked, args.Asked);
    }

    private bool CanSit(Entity<WGShoulderPerchComponent> ent, EntityUid carrier)
    {
        if (_rides.CanRide(carrier, ent))
            return true;

        _popup.PopupEntity(Loc.GetString(HelmetInTheWay(ent, carrier) ? "wg-resomi-seat-helmet" : "wg-resomi-seat-not-now",
            ("carrier", Identity.Entity(carrier, EntityManager))), ent, ent);
        return false;
    }
}
