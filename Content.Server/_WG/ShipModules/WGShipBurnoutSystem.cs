using Content.Shared._WG.ShipModules;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipModules;

/// <summary>
/// Leaves a ship dead for a while after a last argument or a reactor shutdown: whatever the burnout takes from it, and
/// every module it fires locked.
/// </summary>
public sealed partial class WGShipBurnoutSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGShipTuningSystem _tuning = default!;

    private const string TuningKey = "burnout";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipModuleLockEvent>(OnLock);
        SubscribeLocalEvent<WGShipModuleDeactivatedEvent>(OnDeactivated);
    }

    /// <summary>Burns a ship out for a while; a burnout under way is only ever drawn out.</summary>
    public void Start(EntityUid grid, TimeSpan time, WGShipTuning tuning)
    {
        if (TerminatingOrDeleted(grid))
            return;

        var burnout = EnsureComp<WGShipBurnoutComponent>(grid);
        var until = _timing.CurTime + time;
        if (until > burnout.Until)
            burnout.Until = until;
        _tuning.SetExtra(grid, TuningKey, tuning);
    }

    private void OnLock(ref WGShipModuleLockEvent args)
    {
        if (args.Lock == WGShipModuleLock.None && HasComp<WGShipBurnoutComponent>(args.Grid))
            args.Lock = WGShipModuleLock.BurntOut;
    }

    private void OnDeactivated(ref WGShipModuleDeactivatedEvent args)
    {
        if (args.Module.Effect is WGLastArgumentEffect last)
            Start(args.Grid, last.BurnoutTime, last.Burnout);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGShipBurnoutComponent>();
        while (query.MoveNext(out var grid, out var burnout))
        {
            if (now < burnout.Until)
                continue;

            RemCompDeferred<WGShipBurnoutComponent>(grid);
            _tuning.SetExtra(grid, TuningKey, null);
        }
    }
}

/// <summary>On a ship that burnt out, until it comes back.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGShipBurnoutComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}
