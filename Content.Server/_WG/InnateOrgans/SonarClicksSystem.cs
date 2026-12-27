using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>Clicks steadily for a sonar user who asked for it, and keeps track of whether there is air to click in.</summary>
public sealed partial class SonarClicksSystem : EntitySystem
{
    private static readonly TimeSpan AirInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private EchoEarsSystem _echo = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSonarSightComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSonarSightComponent, ComponentRemove>(OnRemove);
        SubscribeLocalEvent<WGSonarSightComponent, WGSteadyClicksActionEvent>(OnSteady);
    }

    private void OnMapInit(Entity<WGSonarSightComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.SteadyActionEntity, ent.Comp.SteadyAction);
    }

    private void OnRemove(Entity<WGSonarSightComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent, ent.Comp.SteadyActionEntity);
    }

    private void OnSteady(Entity<WGSonarSightComponent> ent, ref WGSteadyClicksActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Steady = !ent.Comp.Steady;
        ent.Comp.NextClick = _timing.CurTime;
        _actions.SetToggled(ent.Comp.SteadyActionEntity, ent.Comp.Steady);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGSonarSightComponent, WGEchoEarsComponent>();
        while (query.MoveNext(out var uid, out var sonar, out var ears))
        {
            if (now >= sonar.NextAirCheck)
            {
                sonar.NextAirCheck = now + AirInterval;
                var air = (_atmosphere.GetContainingMixture(uid)?.Pressure ?? 0f) >= ears.MinPressure;
                if (sonar.Air != air)
                {
                    sonar.Air = air;
                    Dirty(uid, sonar);
                }
            }

            if (!sonar.Steady || now < sonar.NextClick)
                continue;

            sonar.NextClick = now + sonar.SteadyInterval;
            if (_mobs.IsAlive(uid) && !HasComp<SleepingComponent>(uid))
                _echo.TryClick((uid, ears), quiet: true);
        }
    }
}
