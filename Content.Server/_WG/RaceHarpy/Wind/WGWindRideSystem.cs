using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._CE.ZLevels.Flight;
using Content.Server._WG.WolfWeather;
using Content.Server.Carrying;
using Content.Server.Electrocution;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.RaceHarpy;
using Content.Shared._WG.RaceHarpy.Wind;
using Content.Shared._WG.WolfWeather;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.Carrying;
using Content.Shared.Clothing;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Tag;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceHarpy.Wind;

/// <summary>
/// Lets a flying Harpy spread its wings and be held up by the planet's own wind, while there is enough of it and open sky
/// overhead. Hovering costs it nothing then, and any hit brings it down.
/// </summary>
public sealed partial class WGWindRideSystem : EntitySystem
{
    [Dependency] private CEZFlightSystem _flight = default!;
    [Dependency] private CEZLevelsSystem _zLevels = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGHarpyBodySystem _body = default!;
    [Dependency] private WGOpenSkySystem _sky = default!;
    [Dependency] private WGWindRiderSystem _rider = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    private static readonly ProtoId<TagPrototype> Hardsuit = "Hardsuit";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>How long after a check the wind still counts as holding, so that no drain falls between two checks.</summary>
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(1.5);

    /// <summary>The most levels of air over a planet's ground to look down through.</summary>
    private const int MaxLevels = 8;

    /// <summary>As in <see cref="WolfLightningSystem"/>: how strong a storm has to be for bolts, and how near one hits.</summary>
    private const float MinStormStrength = 0.5f;
    private const float StrikeRadius = 0.7f;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWindRiderComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGWindRiderComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGWindRiderComponent, WGRideWindActionEvent>(OnAction);
        SubscribeLocalEvent<WGWindRiderComponent, CEFlightStoppedEvent>(OnFlightStopped);
        SubscribeLocalEvent<WGWindRiderComponent, WolfmedBodyHitEvent>(OnHit);
    }

    private void OnMapInit(Entity<WGWindRiderComponent> ent, ref MapInitEvent args)
    {
        EntityUid? action = null;
        _actions.AddAction(ent, ref action, ent.Comp.Action);
        _rider.SetAction(ent, action);
    }

    private void OnShutdown(Entity<WGWindRiderComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGWindRiderComponent> ent, ref WGRideWindActionEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.Riding)
        {
            Stop(ent);
            _body.Tell(ent, "wg-harpy-wind-stop");
            args.Handled = true;
            return;
        }

        args.Handled = TryRide(ent);
    }

    /// <summary>Lets the wind hold up a flying Harpy, or says why it can't.</summary>
    public bool TryRide(Entity<WGWindRiderComponent> ent)
    {
        if (!_body.CanAct(ent))
            return false;

        if (Refusal(ent, out _, out var wind) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return false;
        }

        Carry(ent, wind);
        _actions.SetToggled(ent.Comp.ActionEntity, true);
        _body.Tell(ent, "wg-harpy-wind-start");
        return true;
    }

    private void Carry(Entity<WGWindRiderComponent> ent, Vector2 wind)
    {
        _rider.SetRiding(ent, true, wind);
        _flight.WgHoldUp(ent.Owner, _timing.CurTime + Hold);
    }

    /// <summary>Folds the wings a little: it flies on by its own strength.</summary>
    private void Stop(Entity<WGWindRiderComponent> ent)
    {
        if (!ent.Comp.Riding)
            return;

        _rider.SetRiding(ent, false, Vector2.Zero);
        _flight.WgLetGo(ent.Owner);
        _actions.SetToggled(ent.Comp.ActionEntity, false);
    }

    private void OnFlightStopped(Entity<WGWindRiderComponent> ent, ref CEFlightStoppedEvent args)
    {
        Stop(ent);
    }

    /// <summary>Any hit ends a flight on the wind, however light.</summary>
    private void OnHit(Entity<WGWindRiderComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (!ent.Comp.Riding)
            return;

        _body.Tell(ent, "wg-harpy-wind-hit");
        _flight.DeactivateFlight(ent.Owner);
        Stop(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var due = _timing.CurTime >= _next;
        if (due)
            _next = _timing.CurTime + Interval;

        var query = EntityQueryEnumerator<WGWindRiderComponent>();
        while (query.MoveNext(out var uid, out var rider))
        {
            if (!rider.Riding)
                continue;

            // At once, so the wind never moves someone who can't steer or whom something else holds.
            Entity<WGWindRiderComponent> ent = (uid, rider);
            if (!IsFree(uid))
            {
                Stop(ent);
                _body.Tell(ent, "wg-harpy-wind-held");
                continue;
            }

            if (!due)
                continue;

            if (Refusal(ent, out var surface, out var wind) is { } refusal)
            {
                Stop(ent);
                _body.Tell(ent, refusal);
                continue;
            }

            Carry(ent, wind);
            if (surface != Transform(uid).MapUid)
                RollLightning(uid, surface);
        }
    }

    #region Conditions

    private LocId? Refusal(Entity<WGWindRiderComponent> ent, out EntityUid surface, out Vector2 wind)
    {
        surface = default;
        wind = default;
        if (!TryComp<CEZFlyerComponent>(ent, out var flyer) || !flyer.Active)
            return "wg-harpy-wind-grounded";

        if (!IsFree(ent))
            return "wg-harpy-wind-held";

        if (IsTooHeavy(ent))
            return "wg-harpy-wind-heavy";

        if (!_sky.IsOpen(ent))
            return "wg-harpy-wind-shelter";

        if (!TryGetWind(ent, out surface, out wind) || wind.Length() < ent.Comp.LeastWind)
            return "wg-harpy-wind-calm";

        return null;
    }

    /// <summary>Whether there is a player to steer it who can act, and nothing holds it: no seat, no arms, no leash, no box.</summary>
    private bool IsFree(EntityUid uid)
    {
        var xform = Transform(uid);
        return HasComp<ActorComponent>(uid) && _body.CanAct(uid, popup: false)
               && (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid)
               && !_containers.IsEntityInContainer(uid) && !HasComp<BeingCarriedComponent>(uid)
               && !(TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
               && !(TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled);
    }

    /// <summary>The wind where someone is: that of the ground below, since the air over a planet has no weather of its own.</summary>
    private bool TryGetWind(EntityUid uid, out EntityUid surface, out Vector2 wind)
    {
        wind = default;
        surface = Transform(uid).MapUid ?? EntityUid.Invalid;
        if (!surface.IsValid())
            return false;

        for (var i = 0; i < MaxLevels && !_weather.IsSurface(surface); i++)
        {
            if (!_zLevels.TryMapDown(surface, out var below))
                return false;

            surface = below;
        }

        if (!TryComp<WolfWeatherMapComponent>(surface, out var weather))
            return false;

        wind = weather.Wind;
        return true;
    }

    /// <summary>A hardsuit, a modsuit's plating, anything as slow to walk in as heavy armour, or a person in its arms.</summary>
    private bool IsTooHeavy(Entity<WGWindRiderComponent> ent)
    {
        if (HasComp<CarryingSlowdownComponent>(ent))
            return true;

        if (!_inventory.TryGetSlotEntity(ent, "outerClothing", out var suit))
            return false;

        return _tags.HasTag(suit.Value, Hardsuit) || HasComp<ModPartComponent>(suit)
               || TryComp<ClothingSpeedModifierComponent>(suit, out var drag)
               && MathF.Min(drag.WalkModifier, drag.SprintModifier) < ent.Comp.LightestDrag;
    }

    #endregion

    #region Lightning

    /// <summary>
    /// The storm strikes only what is on the ground's own map, so someone riding in the air above takes the odds here: those
    /// of anyone standing in the open near where a bolt lands.
    /// </summary>
    private void RollLightning(EntityUid uid, EntityUid surface)
    {
        if (!TryComp<WolfWeatherMapComponent>(surface, out var weather))
            return;

        foreach (var entry in weather.Weathers)
        {
            if (!_prototypes.TryIndex(entry.Weather, out var storm) || storm.Lightning is not { } lightning
                || _weather.GetStrength(entry, _timing.CurTime) < MinStormStrength
                || !_random.Prob(StrikeOdds(lightning)))
                continue;

            if (lightning.Bolt is { } bolt)
                SpawnAtPosition(bolt, Transform(uid).Coordinates);

            _audio.PlayPvs(lightning.NearSound, uid);
            _electrocution.TryDoElectrocution(uid, null, lightning.StrikeDamage, TimeSpan.FromSeconds(lightning.StrikeStun), true,
                ignoreInsulation: true);
            return;
        }
    }

    /// <summary>The odds of being hit in one check: how often a bolt falls, times the share of its area that is them.</summary>
    public static float StrikeOdds(WolfWeatherLightning lightning)
    {
        var wait = (lightning.Interval.X + lightning.Interval.Y) / 2f;
        var area = lightning.StrikeRange.Y * lightning.StrikeRange.Y - lightning.StrikeRange.X * lightning.StrikeRange.X;
        if (wait <= 0f || area <= 0f)
            return 0f;

        return Math.Clamp(lightning.StrikeChance * (float) Interval.TotalSeconds / wait * StrikeRadius * StrikeRadius / area, 0f, 1f);
    }

    #endregion
}