using Content.Server._WG.Synthetics;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Body.Events;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>
/// The organs that give points back for what they cost in play: cold blood, a leaky pump and a hungry cell. Thin blood is
/// in <c>WoundBleedingSystem</c>, where wounds clot.
/// </summary>
public sealed partial class OrganDrawbackSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private WGChassisPanelSystem _chassis = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNoShiverComponent, ShiverAttemptEvent>(OnShiver);
    }

    private void OnShiver(Entity<WGNoShiverComponent> ent, ref ShiverAttemptEvent args)
    {
        args.Cancelled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var pumps = EntityQueryEnumerator<WGLeakyPumpComponent>();
        while (pumps.MoveNext(out var uid, out var pump))
        {
            if (Runs(uid))
                Leak((uid, pump), Interval);
        }

        var cells = EntityQueryEnumerator<WGHungryCellComponent>();
        while (cells.MoveNext(out var uid, out var cell))
        {
            if (Runs(uid))
                Drain((uid, cell), Interval);
        }
    }

    /// <summary>A chassis nobody is in loses nothing, as its cell drains only with a mind.</summary>
    private bool Runs(EntityUid uid)
    {
        return !_mobs.IsDead(uid) && (!TryComp<MindContainerComponent>(uid, out var mind) || mind.HasMind);
    }

    /// <summary>Whether a pump loses fluid now, and so makes none. Under its floor it works as any other, so it never kills.</summary>
    public bool IsLeaking(EntityUid uid)
    {
        return TryComp<WGLeakyPumpComponent>(uid, out var pump)
               && TryComp<BloodstreamComponent>(uid, out var blood)
               && _blood.GetBloodLevelPercentage(uid, blood) > pump.Floor;
    }

    /// <summary>Takes what a pump loses in some time. It leaves no puddles, or its owner would flood the ship.</summary>
    public void Leak(Entity<WGLeakyPumpComponent> ent, TimeSpan time)
    {
        if (!IsLeaking(ent)
            || !TryComp<BloodstreamComponent>(ent, out var blood)
            || !_solutions.ResolveSolution(ent.Owner, blood.BloodSolutionName, ref blood.BloodSolution))
            return;

        var before = _blood.GetBloodLevelPercentage(ent, blood);
        _solutions.SplitSolution(blood.BloodSolution.Value, FixedPoint2.New(ent.Comp.LossPerMinute * (float) time.TotalMinutes));
        var after = _blood.GetBloodLevelPercentage(ent, blood);
        foreach (var warning in ent.Comp.Warnings)
        {
            if (before <= warning || after > warning)
                continue;

            _popup.PopupEntity(Loc.GetString("wg-leaky-pump-low", ("percent", (int) MathF.Round(warning * 100f))), ent, ent, PopupType.MediumCaution);
            return;
        }
    }

    /// <summary>Takes the extra charge a chassis uses in some time.</summary>
    public void Drain(Entity<WGHungryCellComponent> ent, TimeSpan time)
    {
        var rate = CompOrNull<SynthBatteryComponent>(ent)?.DrawRate ?? CompOrNull<SiliconComponent>(ent)?.DrainPerSecond ?? 0f;
        if (rate > 0f && _chassis.TryGetCell(ent, out var cell))
            _battery.ChangeCharge(cell.Value, -rate * ent.Comp.Extra * (float) time.TotalSeconds, cell.Value.Comp);
    }
}
