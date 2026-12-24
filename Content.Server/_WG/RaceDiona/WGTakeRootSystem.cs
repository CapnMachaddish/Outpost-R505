using System.Linq;
using System.Numerics;
using Content.Server._WG.Fire;
using Content.Server._WG.RaceVulpkanin;
using Content.Server._WG.Wolfmed.Life;
using Content.Server._WG.Wolfmed.Medical;
using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Take root: a Diona in soil or an empty planter feeds, drinks and slowly mends in bright light, and can't walk until it
/// has pulled its roots out. Anything that moves it, or the ground under it, tears them loose at once.
/// </summary>
public sealed partial class WGTakeRootSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PlantHolderSystem _plants = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGRootedPlanterSystem _planters = default!;
    [Dependency] private WGSoftGroundSystem _ground = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;
    [Dependency] private WolfmedReagentWoundMendSystem _mend = default!;

    private static readonly ProtoId<AlertPrototype> Alert = "WGRooted";
    private const string Water = "Water";

    /// <summary>How far a body can be shifted before its roots give, in tiles.</summary>
    private const float Slack = 0.3f;

    /// <summary>How often the ground underfoot is looked at again.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    /// <summary>Set while a splash of weed killer is done over again.</summary>
    private bool _twice;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTakeRootComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGTakeRootComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGTakeRootComponent, WGTakeRootActionEvent>(OnAction);
        SubscribeLocalEvent<WGTakeRootComponent, WGTakeRootDoAfterEvent>(OnRooted);

        SubscribeLocalEvent<WGRootedComponent, WGPullFreeAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGRootedComponent, WGPullFreeDoAfterEvent>(OnPulledFree);
        SubscribeLocalEvent<WGRootedComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGRootedComponent, KnockedDownEvent>(OnKnockedDown);
        SubscribeLocalEvent<WGRootedComponent, PullStartedMessage>(OnDragged);
        SubscribeLocalEvent<WGRootedComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGRootedComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGRootedComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGRootedComponent, ReactionEntityEvent>(OnSplashed);
        SubscribeLocalEvent<WGRootedComponent, WGFireDamageEvent>(OnBurning);
    }

    private void OnMapInit(Entity<WGTakeRootComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGTakeRootComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        // Paused ones too: a body someone was changed out of is set aside, and leaves its ground behind.
        var query = AllEntityQuery<WGRootedComponent, WGTakeRootComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var rooted, out var comp, out var xform))
        {
            if (!Holds(rooted, xform))
            {
                TearLoose(uid);
                continue;
            }

            if (now >= rooted.NextLook)
            {
                rooted.NextLook = now + LookEvery;
                if (rooted.Planter == null && !OnSoil((uid, comp)))
                {
                    TearLoose(uid);
                    continue;
                }
            }

            if (now < rooted.NextFeed)
                continue;

            rooted.NextFeed = now + comp.Interval;
            Feed((uid, comp), rooted);
        }
    }

    #region Rooting

    private void OnAction(Entity<WGTakeRootComponent> ent, ref WGTakeRootActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGRootedComponent>(ent))
            TryPullFree(ent);
        else
            TryTakeRoot(ent);
    }

    /// <summary>Starts pushing the roots in, or tells the Diona why it can't.</summary>
    public bool TryTakeRoot(Entity<WGTakeRootComponent> ent)
    {
        if (!_body.CanAct(ent) || !CanRoot(ent, out _))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.RootTime, new WGTakeRootDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
                CancelDuplicate = false,
            }))
            return false;

        _audio.PlayPvs(ent.Comp.RustleSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-root-start"), ent, ent);
        return true;
    }

    private void OnRooted(Entity<WGTakeRootComponent> ent, ref WGTakeRootDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (HasComp<WGRootedComponent>(ent) || !_body.CanAct(ent) || !CanRoot(ent, out var planter))
            return;

        var xform = Transform(ent);
        var now = _timing.CurTime;
        var rooted = EnsureComp<WGRootedComponent>(ent);
        rooted.Spot = xform.Coordinates;
        rooted.Map = xform.MapUid;
        rooted.Planter = planter;
        rooted.NextFeed = now + ent.Comp.Interval;
        rooted.NextLook = now + LookEvery;
        if (planter != null)
            EnsureComp<WGRootedPlanterComponent>(planter.Value).Diona = ent;

        _physics.SetLinearVelocity(ent, Vector2.Zero);
        _alerts.ShowAlert(ent, Alert);
        _actions.SetToggled(ent.Comp.ActionEntity, true);
        _popup.PopupEntity(Loc.GetString("wg-diona-root-done", ("user", Identity.Entity(ent, EntityManager))), ent);
    }

    /// <summary>Whether there is something to root in and light to do it by, telling it why not.</summary>
    private bool CanRoot(Entity<WGTakeRootComponent> ent, out EntityUid? planter)
    {
        planter = null;
        if (WhyNot(ent, ref planter) is not { } refusal)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
        return false;
    }

    private string? WhyNot(Entity<WGTakeRootComponent> ent, ref EntityUid? planter)
    {
        var xform = Transform(ent);
        // In a chair, in someone's arms or in a locker its feet aren't on the ground.
        if (!xform.ParentUid.IsValid() || xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid
            || TryComp<PullableComponent>(ent, out var pullable) && pullable.BeingPulled)
            return "wg-diona-root-refuse-loose";

        if (FindPlanter(xform) is { } found)
        {
            if (found.Comp.Seed != null)
                return "wg-diona-root-refuse-planted";

            if (_planters.IsTaken(found))
                return "wg-diona-root-refuse-taken";

            planter = found.Owner;
        }
        else if (!OnSoil(ent))
        {
            return "wg-diona-root-refuse-ground";
        }

        return _body.InBrightLight(ent) ? null : "wg-diona-root-refuse-dark";
    }

    private Entity<PlantHolderComponent>? FindPlanter(TransformComponent xform)
    {
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var anchored = _map.GetAnchoredEntities(gridUid, grid, _map.TileIndicesFor(gridUid, grid, xform.Coordinates));
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp<PlantHolderComponent>(uid, out var holder))
                return (uid.Value, holder);
        }

        return null;
    }

    /// <summary>Whether it stands on soft planet ground, or on soil someone laid.</summary>
    private bool OnSoil(Entity<WGTakeRootComponent> ent)
    {
        if (_ground.TryGetGround(ent, out var ground, out var tile) && _ground.CanDig(ground, tile))
            return true;

        return _turf.TryGetTileRef(Transform(ent).Coordinates, out var here)
               && ent.Comp.Soil.Contains(_turf.GetContentTileDefinition(here.Value).ID);
    }

    #endregion

    #region Pulling free

    /// <summary>
    /// Starts pulling the roots out. It can always be done by anyone awake: cuffs, fire and blows don't stop it.
    /// </summary>
    public bool TryPullFree(Entity<WGTakeRootComponent> ent)
    {
        if (!HasComp<WGRootedComponent>(ent)
            || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.PullTime, new WGPullFreeDoAfterEvent(), ent)
            {
                RequireCanInteract = false,
                MultiplyDelay = false,
                CancelDuplicate = false,
            }))
            return false;

        _audio.PlayPvs(ent.Comp.RustleSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-root-pull"), ent, ent);
        return true;
    }

    private void OnAlert(Entity<WGRootedComponent> ent, ref WGPullFreeAlertEvent args)
    {
        if (args.Handled || !TryComp<WGTakeRootComponent>(ent, out var comp))
            return;

        args.Handled = true;
        TryPullFree((ent, comp));
    }

    private void OnPulledFree(Entity<WGRootedComponent> ent, ref WGPullFreeDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        Release(ent, "wg-diona-root-free");
    }

    /// <summary>
    /// Whether it still stands where it rooted, on the same ground and the same map, and in a planter that stands too and
    /// has had nothing planted in it.
    /// </summary>
    private bool Holds(WGRootedComponent rooted, TransformComponent xform)
    {
        if (xform.MapUid != rooted.Map || xform.ParentUid != rooted.Spot.EntityId
            || Vector2.DistanceSquared(xform.LocalPosition, rooted.Spot.Position) > Slack * Slack)
            return false;

        return rooted.Planter is not { } planter
               || !TerminatingOrDeleted(planter) && Transform(planter).Anchored
               && TryComp<PlantHolderComponent>(planter, out var holder) && holder.Seed == null;
    }

    private void TearLoose(EntityUid uid)
    {
        Release(uid, "wg-diona-root-torn");
    }

    private void Release(EntityUid uid, string message)
    {
        if (!TryComp<WGRootedComponent>(uid, out var rooted) || rooted.LifeStage > ComponentLifeStage.Running)
            return;

        if (rooted.Planter is { } planter && !TerminatingOrDeleted(planter))
            RemComp<WGRootedPlanterComponent>(planter);

        RemComp<WGRootedComponent>(uid);
        if (TerminatingOrDeleted(uid))
            return;

        _alerts.ClearAlert(uid, Alert);
        if (TryComp<WGTakeRootComponent>(uid, out var comp))
        {
            _actions.SetToggled(comp.ActionEntity, false);
            _audio.PlayPvs(comp.RustleSound, uid);
        }

        _popup.PopupEntity(Loc.GetString(message), uid, uid);
    }

    private void OnMobState(Entity<WGRootedComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            TearLoose(ent);
    }

    private void OnKnockedDown(Entity<WGRootedComponent> ent, ref KnockedDownEvent args)
    {
        TearLoose(ent);
    }

    private void OnDragged(Entity<WGRootedComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            TearLoose(ent);
    }

    private void OnRejuvenate(Entity<WGRootedComponent> ent, ref RejuvenateEvent args)
    {
        Release(ent, "wg-diona-root-free");
    }

    #endregion

    #region What the ground gives

    private void Feed(Entity<WGTakeRootComponent> ent, WGRootedComponent rooted)
    {
        var lit = _body.InBrightLight(ent);
        if (lit == rooted.Dark)
        {
            rooted.Dark = !lit;
            _popup.PopupEntity(Loc.GetString(lit ? "wg-diona-root-light" : "wg-diona-root-dark"), ent, ent);
        }

        if (!lit)
            return;

        var planter = CompOrNull<PlantHolderComponent>(rooted.Planter);
        if (planter != null && (planter.WaterLevel < ent.Comp.PlanterWater || planter.NutritionLevel < ent.Comp.PlanterNutrition))
        {
            if (!rooted.Spent)
                _popup.PopupEntity(Loc.GetString("wg-diona-root-spent"), ent, ent);
            rooted.Spent = true;
            return;
        }

        rooted.Spent = false;
        var used = Mend(ent);
        if (TryComp<HungerComponent>(ent, out var hunger)
            && Room(_hunger.GetHunger(hunger), ent.Comp.HungerLimit, ent.Comp.Hunger) is var food and > 0f)
        {
            _hunger.ModifyHunger(ent, food, hunger);
            used = true;
        }

        if (TryComp<ThirstComponent>(ent, out var thirst)
            && Room(thirst.CurrentThirst, ent.Comp.ThirstLimit, ent.Comp.Thirst) is var water and > 0f)
        {
            _thirst.ModifyThirst(ent, thirst, water);
            used = true;
        }

        if (!used || planter == null || rooted.Planter is not { } holder)
            return;

        planter.WaterLevel -= ent.Comp.PlanterWater;
        planter.NutritionLevel -= ent.Comp.PlanterNutrition;
        _plants.UpdateSprite(holder, planter);
    }

    /// <summary>How much of an amount fits under a limit.</summary>
    private static float Room(float current, float limit, float amount)
    {
        return Math.Clamp(limit - current, 0f, amount);
    }

    /// <summary>
    /// Closes a little of the worst bruise or cut, and takes the damage it stood for off with it, no more than that of
    /// either. Nothing knits while the body bleeds, so it never stops a bleed, nor in winter. False if there was nothing to do.
    /// </summary>
    private bool Mend(Entity<WGTakeRootComponent> ent)
    {
        if (CompOrNull<WGSeasonsComponent>(ent)?.Season == WGSeason.Winter || _life.GetBleedRate(ent) > 0f || !TryComp<DamageableComponent>(ent, out var damageable))
            return false;

        var before = damageable.TotalDamage;
        var types = ent.Comp.MendTypes.Select(type => type.Id).ToList();
        var closed = _mend.Mend(ent, types, ent.Comp.Mend, ent.Comp.MendCapabilities);
        return closed > FixedPoint2.Zero || damageable.TotalDamage < before;
    }

    #endregion

    #region What others can do

    private void OnExamined(Entity<WGRootedComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-diona-root-examine", ("user", Identity.Entity(ent, EntityManager))));
    }

    /// <summary>Pours water from an open bucket, or anything else that pours, over the roots.</summary>
    private void OnInteractUsing(Entity<WGRootedComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<WGTakeRootComponent>(ent, out var comp) || !TryComp<ThirstComponent>(ent, out var thirst)
            || !_solutions.TryGetDrainableSolution(args.Used, out var soln, out var solution)
            || solution.Volume <= FixedPoint2.Zero || _openable.IsClosed(args.Used))
            return;

        // Anything mixed into it is for splashing, not for watering.
        var water = solution.GetTotalPrototypeQuantity(Water);
        if (water < solution.Volume)
            return;

        args.Handled = true;
        if (thirst.CurrentThirst >= comp.WateringLimit)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-root-water-full", ("target", Identity.Entity(ent, EntityManager))), ent, args.User);
            return;
        }

        var pour = FixedPoint2.Min(comp.Watering, water);
        if (!_solutions.RemoveReagent(soln.Value, Water, pour))
            return;

        _thirst.ModifyThirst(ent, thirst, Math.Min(pour.Float() * comp.ThirstPerUnit, comp.WateringLimit - thirst.CurrentThirst));
        _audio.PlayPvs(comp.WaterSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-root-water",
            ("user", Identity.Entity(args.User, EntityManager)), ("target", Identity.Entity(ent, EntityManager))), ent);
    }

    /// <summary>Weed killer runs down into the roots, so all it does to the skin happens twice.</summary>
    private void OnSplashed(Entity<WGRootedComponent> ent, ref ReactionEntityEvent args)
    {
        if (_twice || args.Method != ReactionMethod.Touch || !TryComp<WGTakeRootComponent>(ent, out var comp)
            || !comp.WeedKillers.Contains(args.Reagent.ID))
            return;

        _twice = true;
        try
        {
            _reactive.ReactionEntity(ent, args.Method, args.Reagent, args.ReagentQuantity, args.Source);
        }
        finally
        {
            _twice = false;
        }
    }

    private void OnBurning(Entity<WGRootedComponent> ent, ref WGFireDamageEvent args)
    {
        if (TryComp<WGTakeRootComponent>(ent, out var comp))
            args.Weight *= comp.FireMultiplier;
    }

    #endregion
}
