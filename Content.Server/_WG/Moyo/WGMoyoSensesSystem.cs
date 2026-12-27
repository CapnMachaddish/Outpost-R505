using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Radiation.Components;
using Content.Server.Radiation.Systems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Moyo;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Localizations;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Radiation.Components;
using Content.Shared.Stunnable;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A Moyo's station senses: an alert for the radiation it stands in, with words for each change of band that holds
/// and a toggle that stills them, an action that reads pressure, temperature and an artifact beside it, and the
/// price of that last one, a deep-core that a node unlocking nearby can shake loose.
/// </summary>
public sealed partial class WGMoyoSensesSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoArtifactSystem _artifact = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private WGMoyoFeelSystem _feel = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Under this many moles there is nothing around the body to feel.</summary>
    private const float VacuumMoles = 0.5f;

    private readonly HashSet<Entity<WGMoyoSensesComponent>> _nearby = new();
    private readonly HashSet<Entity<XenoArtifactComponent>> _artifacts = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoSensesComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGMoyoSensesComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMoyoSensesComponent, WGMoyoSenseActionEvent>(OnSense);
        SubscribeLocalEvent<WGMoyoSensesComponent, WGMoyoAntennaeActionEvent>(OnAntennae);
        SubscribeLocalEvent<XenoArtifactComponent, ArtifactUnlockingFinishedEvent>(OnUnlockingFinished);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGMoyoSensesComponent>();
        while (query.MoveNext(out var uid, out var senses))
        {
            // The purge takes the receiver away for its burst; the antennae read nothing through it.
            var rads = !_mobState.IsDead(uid) && TryComp(uid, out RadiationReceiverComponent? receiver) ? receiver.CurrentRadiation : 0f;
            SetLevel((uid, senses), GeigerSystem.RadsToLevel(rads));
            Report((uid, senses));
        }
    }

    private void OnStartup(Entity<WGMoyoSensesComponent> ent, ref ComponentStartup args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        _actions.AddAction(ent, ref ent.Comp.AntennaeActionEntity, ent.Comp.AntennaeAction);
    }

    private void OnShutdown(Entity<WGMoyoSensesComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        // Deleted server-side, as the purge's action is.
        foreach (var action in new[] { ent.Comp.ActionEntity, ent.Comp.AntennaeActionEntity })
        {
            if (action is not { } uid)
                continue;

            _actions.RemoveAction(ent, uid);
            QueueDel(uid);
        }

        ent.Comp.ActionEntity = null;
        ent.Comp.AntennaeActionEntity = null;
        _alerts.ClearAlert(ent, ent.Comp.RadiationAlert);
    }

    /// <summary>The alert follows the field at once; the words wait for the level to hold (Report).</summary>
    private void SetLevel(Entity<WGMoyoSensesComponent> ent, GeigerDangerLevel level)
    {
        if (level == ent.Comp.Level)
            return;

        ent.Comp.Level = level;
        if (level == GeigerDangerLevel.None)
            _alerts.ClearAlert(ent, ent.Comp.RadiationAlert);
        else
            _alerts.ShowAlert(ent, ent.Comp.RadiationAlert, (short) level);
    }

    /// <summary>
    /// Puts a change of level into words once it has held: a reactor's field flickers across the bands from one second
    /// to the next, and the words are for arriving and for leaving. The level last spoken of follows the field whether
    /// or not the antennae are stilled, so loosing them never dumps a stale message.
    /// </summary>
    private void Report(Entity<WGMoyoSensesComponent> ent)
    {
        var senses = ent.Comp;
        if (senses.Level == senses.Announced)
        {
            senses.PendingSince = null;
            return;
        }

        senses.PendingSince ??= _timing.CurTime;
        if (_timing.CurTime - senses.PendingSince.Value < TimeSpan.FromSeconds(senses.HoldSeconds))
            return;

        var old = senses.Announced;
        var level = senses.Level;
        senses.Announced = level;
        senses.PendingSince = null;
        if (!senses.Reporting || _mobState.IsDead(ent))
            return;

        if (level == GeigerDangerLevel.None)
        {
            _popup.PopupEntity(Loc.GetString("wg-moyo-radiation-gone"), ent, ent);
            return;
        }

        var band = Loc.GetString($"wg-moyo-radiation-band-{(int) level}");
        if (level < old)
        {
            _popup.PopupEntity(Loc.GetString("wg-moyo-radiation-fall", ("band", band)), ent, ent);
            return;
        }

        var message = FindSource(ent) is { } direction
            ? Loc.GetString("wg-moyo-radiation-rise-from", ("band", band), ("direction", ContentLocalizationManager.FormatDirection(direction)))
            : Loc.GetString("wg-moyo-radiation-rise", ("band", band));
        _popup.PopupEntity(message, ent, ent, level >= GeigerDangerLevel.High ? PopupType.MediumCaution : PopupType.Small);
    }

    private void OnAntennae(Entity<WGMoyoSensesComponent> ent, ref WGMoyoAntennaeActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        SetReporting(ent, !ent.Comp.Reporting);
    }

    /// <summary>Lets the antennae speak of the radiation they feel, or stills them. The alert shows either way.</summary>
    public void SetReporting(Entity<WGMoyoSensesComponent> ent, bool reporting)
    {
        if (ent.Comp.Reporting == reporting)
            return;

        ent.Comp.Reporting = reporting;
        _actions.SetToggled(ent.Comp.AntennaeActionEntity, !reporting);
        _popup.PopupEntity(Loc.GetString(reporting ? "wg-moyo-antennae-loosed" : "wg-moyo-antennae-stilled"), ent, ent);
    }

    /// <summary>The way to the source that weighs most on the body: intensity over distance, on its own map.</summary>
    private Direction? FindSource(Entity<WGMoyoSensesComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent);
        var best = 0f;
        Direction? found = null;
        var sources = EntityQueryEnumerator<RadiationSourceComponent, TransformComponent>();
        while (sources.MoveNext(out var uid, out var source, out var xform))
        {
            if (!source.Enabled || xform.MapID != here.MapId)
                continue;

            var offset = _transform.GetWorldPosition(xform) - here.Position;
            var distance = offset.Length();
            if (distance > ent.Comp.SourceRange)
                continue;

            var weight = source.Intensity / MathF.Max(distance, 1f);
            if (weight <= best)
                continue;

            best = weight;
            found = distance < 0.5f ? null : offset.GetDir();
        }

        return found;
    }

    private void OnSense(Entity<WGMoyoSensesComponent> ent, ref WGMoyoSenseActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var air = _atmosphere.GetContainingMixture(ent.Owner);
        string message;
        if (air == null || air.TotalMoles < VacuumMoles)
            message = Loc.GetString("wg-moyo-sense-void");
        else
        {
            var celsius = air.Temperature - Atmospherics.T0C;
            message = Loc.GetString("wg-moyo-sense-air",
                ("pressureBand", Loc.GetString($"wg-moyo-sense-pressure-{PressureBand(air.Pressure)}")),
                ("pressure", MathF.Round(air.Pressure)),
                ("temperatureBand", Loc.GetString($"wg-moyo-sense-temperature-{TemperatureBand(celsius, GetColdLine(ent))}")),
                ("temperature", MathF.Round(celsius)));
        }

        if (FeelArtifact(ent) is { } artifact)
            message += "\n" + artifact;

        if (HasComp<WGMoyoFeelComponent>(ent))
            message += "\n" + _feel.Describe(ent);

        _popup.PopupEntity(message, ent, ent, PopupType.Medium);
    }

    /// <summary>The word for a pressure in kilopascals: one atmosphere is "steady", under a kilopascal "empty".</summary>
    public static string PressureBand(float kilopascals) => kilopascals switch
    {
        < 1f => "empty",
        < 20f => "sparse",
        < 50f => "thin",
        < 120f => "steady",
        < 550f => "heavy",
        _ => "crushing",
    };

    /// <summary>
    /// The word for an air temperature in Celsius, with the Moyo's own lines at the ends: "searing" from 42, where the
    /// body starts to burn, and "biting" under its cold line, where it starts to freeze: -73, or a Shelf-Born's own.
    /// </summary>
    public static string TemperatureBand(float celsius, float coldLine = -73f) => celsius switch
    {
        >= 42f => "searing",
        >= 30f => "hot",
        >= 23f => "warm",
        >= 13f => "neutral",
        >= 0f => "cool",
        _ => celsius >= coldLine ? "cold" : "biting",
    };

    private float GetColdLine(EntityUid uid)
    {
        return TryComp(uid, out TemperatureComponent? temperature) ? temperature.ColdDamageThreshold - Atmospherics.T0C : -73f;
    }

    /// <summary>What the body feels of the nearest artifact in range: how much of it is open, and whether it is stirring.</summary>
    private string? FeelArtifact(Entity<WGMoyoSensesComponent> ent)
    {
        _artifacts.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.ArtifactRange, _artifacts);
        if (_artifacts.Count == 0)
            return null;

        var artifact = _artifacts.First();
        var open = _artifact.GetAllNodes(artifact).Where(node => !node.Comp.Locked).ToList();
        return Loc.GetString(HasComp<XenoArtifactUnlockingComponent>(artifact) ? "wg-moyo-sense-artifact-stirring" : "wg-moyo-sense-artifact",
            ("nodes", open.Count),
            ("depth", open.Count == 0 ? 0 : open.Max(node => node.Comp.Depth)));
    }

    /// <summary>
    /// A node came open: every deep-core close enough to feel the artifact risks being shaken by it, more the more of
    /// the artifact is already open and the deeper the node sat.
    /// </summary>
    private void OnUnlockingFinished(Entity<XenoArtifactComponent> ent, ref ArtifactUnlockingFinishedEvent args)
    {
        if (args.UnlockedNode is not { } unlocked || !TryComp(unlocked, out XenoArtifactNodeComponent? node))
            return;

        var open = _artifact.GetAllNodes(ent).Count(other => !other.Comp.Locked);
        _nearby.Clear();
        // Wide enough for any configured range; each body's own range decides.
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 10f, _nearby);
        var here = _transform.GetMapCoordinates(ent);
        foreach (var moyo in _nearby)
        {
            if (!_mobState.IsAlive(moyo) ||
                (_transform.GetMapCoordinates(moyo).Position - here.Position).Length() > moyo.Comp.ArtifactRange)
                continue;

            if (_random.Prob(GetFlareChance(moyo.Comp, open, node.Depth)))
                Flare(moyo);
        }
    }

    /// <summary>The chance one unlocking shakes the deep-core, for an artifact with this many nodes open, at this depth.</summary>
    public static float GetFlareChance(WGMoyoSensesComponent senses, int openNodes, int depth)
    {
        var chance = senses.FlareChance + senses.FlareChancePerNode * Math.Max(openNodes - 1, 0) + senses.FlareChancePerDepth * Math.Max(depth, 0);
        return Math.Clamp(chance, 0f, senses.FlareChanceMax);
    }

    /// <summary>The deep-core's field slips: the body drops, and a burst of the core's heat goes through it.</summary>
    public void Flare(Entity<WGMoyoSensesComponent> ent)
    {
        _popup.PopupEntity(Loc.GetString("wg-moyo-core-flare"), ent, ent, PopupType.LargeCaution);
        _stun.TryParalyze(ent, TimeSpan.FromSeconds(ent.Comp.FlareStun), true);
        if (TryComp(ent, out TemperatureComponent? temperature))
            _temperature.ChangeHeat(ent, ent.Comp.FlareHeat, ignoreHeatResistance: true, temperature);
    }
}
