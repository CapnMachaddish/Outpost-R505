using Content.Server._Crescent.ShipShields;
using Content.Shared._WG.ShipModules;
using Content.Shared._WG.ShipShields;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipModules;

/// <summary>Runs the heat sinks: the emergency flush and the heat exchanger.</summary>
public sealed partial class WGHeatSinkSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ShipShieldsSystem _shields = default!;

    private static readonly TimeSpan PlumeInterval = TimeSpan.FromSeconds(0.2);
    private const float ExchangeInterval = 0.5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipModuleLockEvent>(OnLock);
        SubscribeLocalEvent<WGShipModuleActivateAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShipModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<WGShipModuleDeactivatedEvent>(OnDeactivated);
    }

    private void OnLock(ref WGShipModuleLockEvent args)
    {
        if (args.Lock != WGShipModuleLock.None)
            return;

        switch (args.Module.Effect)
        {
            case WGEmergencyFlushEffect when HasComp<WGShipVentingComponent>(args.Grid):
                args.Lock = WGShipModuleLock.Venting;
                break;
            case WGEmergencyFlushEffect when HasComp<WGShipOverloadedComponent>(args.Grid):
                args.Lock = WGShipModuleLock.Overloaded;
                break;
        }
    }

    /// <summary>Refuses a flush with next to nothing to shed, so it isn't wasted.</summary>
    private void OnAttempt(ref WGShipModuleActivateAttemptEvent args)
    {
        if (args.Cancelled || args.Module.Effect is not WGEmergencyFlushEffect flush)
            return;

        var (heat, capacity) = _shields.GetWolfgateShipHeat(args.Grid);
        if (heat - _shields.GetWolfgateShipHardHeat(args.Grid) >= capacity * flush.MinHeat)
            return;

        args.Cancelled = true;
        args.Reason = "wg-ship-module-flush-cold";
    }

    private void OnActivated(ref WGShipModuleActivatedEvent args)
    {
        switch (args.Module.Effect)
        {
            case WGEmergencyFlushEffect flush:
                var active = EnsureComp<WGEmergencyFlushActiveComponent>(args.Grid);
                active.Left = _shields.GetWolfgateShipHeat(args.Grid).Heat - _shields.GetWolfgateShipHardHeat(args.Grid);
                active.Rate = active.Left / MathF.Max(flush.FlushTime, 0.1f);
                active.NextPlume = _timing.CurTime + PlumeInterval;
                _shields.EmitWolfgatePlumes(args.Grid, true);
                break;
            case WGHeatExchangerEffect exchanger:
                EnsureComp<WGHeatExchangerActiveComponent>(args.Grid).Rate = exchanger.Rate;
                break;
        }
    }

    private void OnDeactivated(ref WGShipModuleDeactivatedEvent args)
    {
        switch (args.Module.Effect)
        {
            case WGEmergencyFlushEffect:
                RemCompDeferred<WGEmergencyFlushActiveComponent>(args.Grid);
                break;
            case WGHeatExchangerEffect:
                RemCompDeferred<WGHeatExchangerActiveComponent>(args.Grid);
                break;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var flushes = EntityQueryEnumerator<WGEmergencyFlushActiveComponent>();
        while (flushes.MoveNext(out var grid, out var flush))
        {
            if (flush.Left <= 0f)
                continue;

            var step = MathF.Min(flush.Left, flush.Rate * frameTime);
            flush.Left -= step;
            _shields.ShedWolfgateSoftHeat(grid, step);
            if (now < flush.NextPlume)
                continue;

            flush.NextPlume = now + PlumeInterval;
            _shields.EmitWolfgatePlumes(grid, false);
        }

        var exchangers = EntityQueryEnumerator<WGHeatExchangerActiveComponent>();
        while (exchangers.MoveNext(out var grid, out var exchanger))
        {
            exchanger.Accumulator += frameTime;
            if (exchanger.Accumulator < ExchangeInterval)
                continue;

            var elapsed = exchanger.Accumulator;
            exchanger.Accumulator = 0f;
            if (!_shields.IsWolfgateShieldHardened(grid))
                _shields.SoftenWolfgateHardHeat(grid, _shields.GetWolfgateShipHeat(grid).Capacity * exchanger.Rate * elapsed);
        }
    }
}

/// <summary>An emergency flush under way on a ship's grid.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGEmergencyFlushActiveComponent : Component
{
    /// <summary>Soft heat still to shed.</summary>
    [ViewVariables]
    public float Left;

    /// <summary>Soft heat shed each second.</summary>
    [ViewVariables]
    public float Rate;

    /// <summary>When the next plumes leave the hull.</summary>
    [ViewVariables]
    public TimeSpan NextPlume;
}

/// <summary>A heat exchanger running on a ship's grid.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGHeatExchangerActiveComponent : Component
{
    /// <summary>Share of the ship's capacity turned from hard to soft each second.</summary>
    [ViewVariables]
    public float Rate;

    [ViewVariables]
    public float Accumulator;
}
