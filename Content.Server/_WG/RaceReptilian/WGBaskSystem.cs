using Content.Server._Mono.Temperature.Components;
using Content.Server._Mono.Temperature.Systems;
using Content.Server._WG.Planets;
using Content.Server._WG.Warmth;
using Content.Server.Actions;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Shared._WG.RaceReptilian;
using Content.Shared._WG.Warmth;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Temperature;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceReptilian;

/// <summary>
/// Basking: a lizard lies in the reach of a fire or a heater, or under a hot sky, for a minute and then loses heat half
/// as fast for a while. It never warms, speeds up or heals the body by itself.
/// </summary>
public sealed partial class WGBaskSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityRadiusHeaterSystem _heaters = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGPlanetClimateSystem _climate = default!;
    [Dependency] private WGReptilianLookSystem _look = default!;
    [Dependency] private WGReptilianReadySystem _ready = default!;
    [Dependency] private WGWarmthSystem _warmth = default!;

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    private readonly HashSet<Entity<WGBaskingComponent>> _beside = new();
    private readonly HashSet<Entity<EntityRadiusHeaterComponent>> _fires = new();
    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBaskComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBaskComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGBaskComponent, WGBaskActionEvent>(OnBask);
        SubscribeLocalEvent<WGBaskComponent, WGBaskDoAfterEvent>(OnBaskDone);
        SubscribeLocalEvent<WGBaskedComponent, ModifyChangedTemperatureEvent>(OnModifyTemperature);
        SubscribeLocalEvent<WGBaskedComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<WGBaskComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGBaskComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnBask(Entity<WGBaskComponent> ent, ref WGBaskActionEvent args)
    {
        TryBask(ent);
    }

    /// <summary>Starts basking, or says why not. Asking again while basking stops it.</summary>
    public bool TryBask(Entity<WGBaskComponent> ent)
    {
        if (_ready.Refuses(ent))
            return false;

        if (!_standing.IsDown(ent))
        {
            _ready.Tell(ent, "wg-reptilian-bask-stand");
            return false;
        }

        if (IsSoaked(ent))
        {
            _ready.Tell(ent, "wg-reptilian-bask-wet");
            return false;
        }

        if (!HasHeat(ent))
        {
            _ready.Tell(ent, "wg-reptilian-bask-no-heat");
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.BaskTime, new WGBaskDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            RequireCanInteract = false,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        var basking = EnsureComp<WGBaskingComponent>(ent);
        basking.DoAfter = id;
        basking.Company.Clear();
        _popup.PopupEntity(Loc.GetString("wg-reptilian-bask-start"), ent, ent);
        return true;
    }

    /// <summary>Whether real warmth reaches the body: a lit fire, a running heater, or a hot world's sky by day.</summary>
    public bool HasHeat(Entity<WGBaskComponent> ent)
    {
        var xform = Transform(ent);
        if (NearStandingFire(ent, xform))
            return true;

        return xform.MapUid is { } map &&
               _climate.GetOutsideTemperature(map) >= ent.Comp.HotAir &&
               !_climate.IsNight(map) &&
               _warmth.IsOpen(ent, xform, out _, out _);
    }

    /// <summary>
    /// Whether a lit fire or a running heater on the ground reaches the body with no wall between. One that someone
    /// holds or wears, or that is in a container, doesn't count.
    /// </summary>
    private bool NearStandingFire(EntityUid uid, TransformComponent xform)
    {
        // The cheap answer first: nothing warm here at all.
        if (!_warmth.NearFire(xform))
            return false;

        _fires.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, EntityRadiusHeaterSystem.MaxRadius, _fires, LookupFlags.Uncontained);
        foreach (var fire in _fires)
        {
            var fireXform = Transform(fire.Owner);
            if (fireXform.ParentUid != fireXform.GridUid && fireXform.ParentUid != fireXform.MapUid ||
                HasComp<MobStateComponent>(fire.Owner) ||
                !_heaters.IsActive(fire.Owner, fire.Comp))
                continue;

            // A range of zero only asks whether something stands between.
            if (xform.Coordinates.TryDistance(EntityManager, fireXform.Coordinates, out var distance) &&
                distance < fire.Comp.Radius &&
                _interaction.InRangeUnobstructed(uid, fire.Owner, range: 0f))
                return true;
        }

        return false;
    }

    private bool IsSoaked(EntityUid uid)
    {
        return CompOrNull<WGWarmthComponent>(uid)?.Soaked == true;
    }

    private void OnBaskDone(Entity<WGBaskComponent> ent, ref WGBaskDoAfterEvent args)
    {
        if (args.Handled || !TryComp<WGBaskingComponent>(ent, out var basking))
            return;

        args.Handled = true;
        // Someone who only lay down at the end, or got up at once, was no company.
        var company = 0;
        foreach (var seconds in basking.Company.Values)
        {
            if (seconds >= ent.Comp.BaskTime.TotalSeconds / 2)
                company++;
        }

        RemComp<WGBaskingComponent>(ent);
        if (args.Cancelled)
        {
            _ready.Tell(ent, "wg-reptilian-bask-stop");
            return;
        }

        var extra = ent.Comp.CompanyTime * company;
        if (extra > ent.Comp.MaxCompanyTime)
            extra = ent.Comp.MaxCompanyTime;

        var length = ent.Comp.WarmTime + extra;
        var basked = EnsureComp<WGBaskedComponent>(ent);
        var ends = _timing.CurTime + length;
        if (ends > basked.EndsAt)
            basked.EndsAt = ends;

        _popup.PopupEntity(Loc.GetString("wg-reptilian-bask-done", ("minutes", (int) Math.Round(length.TotalMinutes))), ent, ent);
    }

    /// <summary>Only cooling toward or under normal slows. A cryo pod still chills, and an overheated body still sheds heat.</summary>
    private void OnModifyTemperature(Entity<WGBaskedComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        if (args.TemperatureDelta >= 0f || HasComp<InsideCryoPodComponent>(ent) || IsOverNormal(ent))
            return;

        args.SlowCooling(ent.Comp.CoolingCoefficient);
    }

    private bool IsOverNormal(EntityUid uid)
    {
        return TryComp<TemperatureComponent>(uid, out var temperature) &&
               TryComp<ThermalRegulatorComponent>(uid, out var regulator) &&
               temperature.CurrentTemperature > regulator.NormalBodyTemperature;
    }

    private void OnExamined(Entity<WGBaskedComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _look.ShowsFace(ent))
            args.PushMarkup(Loc.GetString("wg-reptilian-bask-examine", ("target", Identity.Entity(ent, EntityManager))));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;
        TickBasking();
        TickBasked();
    }

    /// <summary>Stops a lizard whose heat went out, who got up, got wet or can't act, and counts who lies beside it.</summary>
    private void TickBasking()
    {
        var query = EntityQueryEnumerator<WGBaskingComponent, WGBaskComponent, TransformComponent>();
        var stopped = new List<DoAfterId?>();
        while (query.MoveNext(out var uid, out var basking, out var bask, out var xform))
        {
            if (!_ready.CanAct(uid) || !_standing.IsDown(uid) || IsSoaked(uid) || !HasHeat((uid, bask)))
            {
                stopped.Add(basking.DoAfter);
                continue;
            }

            _beside.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, bask.CompanyRange, _beside);
            foreach (var other in _beside)
            {
                if (other.Owner != uid)
                    basking.Company[other.Owner] = basking.Company.GetValueOrDefault(other.Owner) + 1;
            }
        }

        foreach (var id in stopped)
        {
            _doAfter.Cancel(id);
        }
    }

    private void TickBasked()
    {
        var query = EntityQueryEnumerator<WGBaskedComponent>();
        while (query.MoveNext(out var uid, out var basked))
        {
            var soaked = IsSoaked(uid);
            if (!soaked && _timing.CurTime < basked.EndsAt)
                continue;

            _ready.Tell(uid, soaked ? "wg-reptilian-bask-soaked" : "wg-reptilian-bask-over");
            RemCompDeferred(uid, basked);
        }
    }
}
