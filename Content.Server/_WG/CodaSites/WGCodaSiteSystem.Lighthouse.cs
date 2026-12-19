using System.Linq;
using Content.Server._WG.FieldOfDreams;
using Content.Server._WG.Lattice;
using Content.Shared.Chat;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Strip.Components;
using Content.Shared.Tiles;
using Content.Shared.Tools.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.CodaSites;

/// <summary>The Lighthouse as it is placed, and its rules, which send whoever breaks one to the Field of Dreams.</summary>
public sealed partial class WGCodaSiteSystem
{
    [Dependency] private WGFieldOfDreamsSystem _dreams = default!;

    private const string KeeperProto = "WGLighthouseKeeper";
    private const string RelayAnchor = "WGLatticeRelayAnchor";
    private const string StationAnchor = "WGLatticeStationAnchor";

    /// <summary>What nobody takes from the Lighthouse: its anchors and its stabiliser.</summary>
    private static readonly string[] Wards = { StationAnchor, RelayAnchor, "WGLatticeStabiliser", "MiniStationAnchor" };

    /// <summary>
    /// A tool put to something is seen here before it is taken for a wrench or a screwdriver. Every subscription this
    /// system makes to that event has to share one ordering, the Last Anchor's feeding included.
    /// </summary>
    private static readonly Type[] BeforeTools =
    {
        typeof(Content.Shared.Construction.EntitySystems.AnchorableSystem),
        typeof(Content.Server.Construction.ConstructionSystem),
    };

    private void InitializeLighthouse()
    {
        SubscribeLocalEvent<WGLighthouseWardComponent, UnanchorAttemptEvent>(OnWardUnanchored);
        SubscribeLocalEvent<WGLighthouseWardComponent, InteractUsingEvent>(OnWardWorkedOn, before: BeforeTools);
        SubscribeLocalEvent<WGLighthouseWardComponent, BeforeDamageChangedEvent>(OnWardHarmed);
        SubscribeLocalEvent<WGLighthouseKeeperComponent, BeforeDamageChangedEvent>(OnKeeperHarmed);
        SubscribeLocalEvent<WGLighthouseKeeperComponent, StrippingSlotButtonPressed>(OnKeeperStripped);
    }

    /// <summary>
    /// Turns every docking airlock on a grid to face the open space beside it, so a dock drawn the wrong way round
    /// still takes a ship. One with open space on no side, or on more than one, is left as drawn.
    /// </summary>
    public int FaceDocksOut(EntityUid grid, MapGridComponent gridComp)
    {
        var sides = new (Vector2i Out, Angle Rotation)[]
        {
            (new Vector2i(0, -1), Angle.Zero), (new Vector2i(1, 0), Angle.FromDegrees(90)),
            (new Vector2i(0, 1), Angle.FromDegrees(180)), (new Vector2i(-1, 0), Angle.FromDegrees(270)),
        };
        var turned = 0;
        var docks = EntityQueryEnumerator<Content.Server.Shuttles.Components.DockingComponent, TransformComponent>();
        while (docks.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            var tile = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
            var open = sides.Where(side => _map.GetTileRef(grid, gridComp, tile + side.Out).Tile.IsEmpty).ToList();
            if (open.Count != 1 || xform.LocalRotation.EqualsApprox(open[0].Rotation, 0.01))
                continue;

            _transform.SetLocalRotation(uid, open[0].Rotation, xform);
            turned++;
        }

        return turned;
    }

    /// <summary>
    /// Makes a grid the Lighthouse: self-powered, aired and protected, its relay anchor made a station's own, its
    /// anchors and stabiliser warded, and the keeper set down in the middle of it if the map didn't bring him.
    /// </summary>
    public void PrepareLighthouse(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        EnsureComp<WGLighthouseComponent>(grid);
        // A map drawn in the mapper is saved as "grid": it is the Lighthouse, and says so to whoever comes aboard.
        _meta.SetEntityName(grid, Loc.GetString("wg-codasite-lighthouse-name"));
        var info = EnsureComp<Content.Shared._Crescent.Vessel.VesselInfoComponent>(grid);
        info.Description = Loc.GetString("wg-codasite-lighthouse-arriving");
        Dirty(grid, info);
        EnsureComp<WGSelfPoweredGridComponent>(grid);
        EnsureComp<WGCodaHazardImmuneComponent>(grid);
        var air = EnsureComp<WGFixedAtmosphereComponent>(grid);
        air.Pressure = 101.3f;
        air.Temperature = 293.15f;
        var guard = EnsureComp<ProtectedGridComponent>(grid);
        guard.PreventFloorRemoval = true;
        guard.PreventFloorPlacement = true;
        guard.PreventRCDUse = true;
        Dirty(grid, guard);

        FaceDocksOut(grid, gridComp);

        var keeper = false;
        var wards = 0;
        foreach (var uid in GridEntities(grid))
        {
            if (HasComp<WGLighthouseKeeperComponent>(uid))
                keeper = true;

            if (MetaData(uid).EntityPrototype?.ID is not { } id || !Wards.Contains(id))
                continue;

            var ward = uid;
            // A relay is what a crew builds, and wants fuel. The Lighthouse stands on a station's own anchor.
            if (id == RelayAnchor)
            {
                var xform = Transform(uid);
                ward = SpawnAttachedTo(StationAnchor, xform.Coordinates);
                Transform(ward).LocalRotation = xform.LocalRotation;
                QueueDel(uid);
            }

            EnsureComp<WGLighthouseWardComponent>(ward);
            wards++;
        }

        if (!keeper)
            SpawnAttachedTo(KeeperProto, SafeSpot(new EntityCoordinates(grid, gridComp.LocalAABB.Center), 6));

        Log.Info($"The Lighthouse: {wards} anchors and stabilisers warded, keeper {(keeper ? "found aboard" : "set down")}.");
    }

    // The rules.

    /// <summary>Whether something is aboard a Lighthouse: a ward carried off by an admin is a ward of nothing.</summary>
    private bool AtLighthouse(EntityUid uid)
    {
        return Transform(uid).GridUid is { } grid && HasComp<WGLighthouseComponent>(grid);
    }

    private void OnWardUnanchored(Entity<WGLighthouseWardComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (!AtLighthouse(ent))
            return;

        args.Cancel();
        Trespass(args.User, ent, "wg-codasite-rule-ward");
    }

    /// <summary>Any tool put to an anchor or the stabiliser: a wrench, a screwdriver, a crowbar, a welder.</summary>
    private void OnWardWorkedOn(Entity<WGLighthouseWardComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<ToolComponent>(args.Used) || !AtLighthouse(ent))
            return;

        args.Handled = true;
        Trespass(args.User, ent, "wg-codasite-rule-ward");
    }

    private void OnWardHarmed(Entity<WGLighthouseWardComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!args.Damage.AnyPositive() || !AtLighthouse(ent))
            return;

        // What the Lighthouse stands on is not broken: not by a hand, a mech, a ship's gun or a bomb nobody owns up to.
        args.Cancelled = true;
        if (args.Origin is { } origin && Offender(origin) is { } offender)
            Strike(offender, ent, "wg-codasite-rule-ward");
    }

    private void OnKeeperHarmed(Entity<WGLighthouseKeeperComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Origin is { } origin && args.Damage.AnyPositive() && Offender(origin) is { } offender)
            Strike(offender, ent, "wg-codasite-rule-harm");
    }

    /// <summary>
    /// Whoever is answerable for a blow: the one who struck it, or whoever is inside the mech, vehicle or other thing
    /// that did.
    /// </summary>
    private EntityUid? Offender(EntityUid origin)
    {
        if (HasComp<ActorComponent>(origin))
            return origin;

        var looked = 0;
        var inside = new Stack<EntityUid>();
        inside.Push(origin);
        while (inside.TryPop(out var parent) && looked < 64)
        {
            var children = Transform(parent).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (HasComp<ActorComponent>(child))
                    return child;

                looked++;
                inside.Push(child);
            }
        }

        return null;
    }

    /// <summary>When each visitor was last told to stop: harm might be a slip, so it is answered with a word first.</summary>
    private readonly Dictionary<Robust.Shared.Network.NetUserId, TimeSpan> _warned = new();

    /// <summary>
    /// Harm done at the Lighthouse. The first time, the keeper says to stop; any time after that, once the warning has
    /// had a moment to be heard, it is the Field of Dreams.
    /// </summary>
    private void Strike(EntityUid offender, EntityUid against, string rule)
    {
        if (!TryComp<ActorComponent>(offender, out var actor) || !IsVisitor(offender) || _dreams.IsDreaming(offender)
            || Transform(against).GridUid is not { } grid || !HasComp<WGLighthouseComponent>(grid))
            return;

        var now = _timing.CurTime;
        var user = actor.PlayerSession.UserId;
        if (_warned.TryGetValue(user, out var warned))
        {
            // A burst of shots is one mistake, not several.
            if (now - warned >= TimeSpan.FromSeconds(3))
                Trespass(offender, against, rule);
            return;
        }

        _warned[user] = now;
        TurnSong(grid, 0.5f, TimeSpan.FromSeconds(20));
        if (ResidentOn<WGLighthouseKeeperComponent>(grid) is { } keeper)
            Say(keeper, "wg-codasite-rule-warn", ("name", Name(offender)));
        _popup.PopupEntity(Loc.GetString("wg-codasite-rule-warned"), offender, actor.PlayerSession, PopupType.LargeCaution);
    }

    private void OnKeeperStripped(Entity<WGLighthouseKeeperComponent> ent, ref StrippingSlotButtonPressed args)
    {
        Trespass(args.Actor, ent, "wg-codasite-rule-strip");
    }

    /// <summary>
    /// Someone broke one of the Lighthouse's rules: the keeper says so, and they are in the Field of Dreams. Returns
    /// false for anyone who isn't a living player, or is there already.
    /// </summary>
    private bool Trespass(EntityUid offender, EntityUid against, string rule)
    {
        if (!TryComp<ActorComponent>(offender, out var actor) || !IsVisitor(offender) || _dreams.IsDreaming(offender))
            return false;

        // Only aboard the Lighthouse: a warded anchor carried off by an admin is nobody's business.
        if (Transform(against).GridUid is not { } grid || !HasComp<WGLighthouseComponent>(grid))
            return false;

        var keepers = EntityQueryEnumerator<WGLighthouseKeeperComponent, TransformComponent>();
        while (keepers.MoveNext(out var keeper, out _, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            _chat.TrySendInGameICMessage(keeper, Loc.GetString(rule, ("name", Name(offender))), InGameICChatType.Speak, false, true);
            break;
        }

        _popup.PopupEntity(Loc.GetString("wg-codasite-rule-taken"), offender, actor.PlayerSession, PopupType.LargeCaution);
        TurnSong(grid, 1f, TimeSpan.FromSeconds(90));
        Log.Info($"{ToPrettyString(offender)} broke a rule of the Lighthouse ({rule}) and was sent to the Field of Dreams.");
        return _dreams.Banish(offender);
    }
}
