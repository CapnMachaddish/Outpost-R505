using Content.Server.Atmos.Piping.Binary.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Examine;
using Robust.Shared.Timing;

namespace Content.Server._WG.PumpFlow;

/// <summary>Tells whoever examines a running gas pump how much it moves, and why it moves no more.</summary>
public sealed partial class WGPumpFlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How far back the average reaches, in seconds.</summary>
    private const float Smoothing = 2f;

    /// <summary>Less than this, in moles a second, counts as nothing.</summary>
    private const float Trickle = 0.05f;

    /// <summary>A pump that took this share of its intake pipe's gas has emptied it.</summary>
    private const float EmptiedShare = 0.98f;

    /// <summary>A pump that hasn't run for this long is off. Longer than the slowest atmos step.</summary>
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPumpFlowComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Notes a cycle in which a pump moved gas.</summary>
    /// <param name="moved">Moles it moved.</param>
    /// <param name="held">Moles its intake pipe held before.</param>
    /// <param name="dt">Seconds the cycle stands for.</param>
    /// <param name="limit">What held it back if it moved next to nothing and left gas in its intake pipe.</param>
    public void Moved(EntityUid pump, float moved, float held, float dt, WGPumpIdle limit = WGPumpIdle.None)
    {
        var emptied = held > 0f && moved >= held * EmptiedShare;
        var trickle = moved < Trickle * dt;
        Note(pump, moved, emptied, !trickle ? WGPumpIdle.None : emptied ? WGPumpIdle.NoGas : limit, dt);
    }

    /// <summary>Notes that a pump is off or has no power.</summary>
    public void Stopped(EntityUid pump)
    {
        if (TryComp<WGPumpFlowComponent>(pump, out var flow))
            flow.LastRun = null;
    }

    /// <summary>Notes a cycle in which a running pump moved nothing.</summary>
    public void Idled(EntityUid pump, WGPumpIdle why, float dt)
    {
        Note(pump, 0f, false, why, dt);
    }

    private void Note(EntityUid pump, float moved, bool emptied, WGPumpIdle idle, float dt)
    {
        if (dt <= 0f)
            return;

        var flow = EnsureComp<WGPumpFlowComponent>(pump);
        var running = Running(flow);
        // A grid with nobody near runs its cycles further apart than the time they stand for.
        var elapsed = running ? (float) (_timing.CurTime - flow.LastRun!.Value).TotalSeconds : dt;
        if (elapsed <= 0f)
            elapsed = dt;

        // One that was just switched on, or has now idled twice in a row, goes by this cycle and not by what it did before.
        var weight = running && (idle == WGPumpIdle.None || flow.Idle == WGPumpIdle.None) ? 1f - MathF.Exp(-elapsed / Smoothing) : 1f;
        flow.Rate += (moved / elapsed - flow.Rate) * weight;
        flow.Emptied += ((emptied ? 1f : 0f) - flow.Emptied) * weight;
        flow.Idle = idle;
        flow.LastRun = _timing.CurTime;
    }

    private bool Running(WGPumpFlowComponent flow)
    {
        return flow.LastRun is { } last && _timing.CurTime - last <= Stale;
    }

    /// <summary>What a pump is doing: moles a second, and whether it takes all the gas its intake pipe gets. False if it isn't running.</summary>
    public bool TryGetFlow(EntityUid pump, out float rate, out bool emptying)
    {
        rate = 0f;
        emptying = false;
        if (!TryComp<WGPumpFlowComponent>(pump, out var flow) || !Running(flow) || SwitchedOff(pump))
            return false;

        rate = flow.Rate;
        emptying = flow.Rate >= Trickle && flow.Emptied > 0.5f;
        return true;
    }

    /// <summary>Whether the pump was switched off, which it only reports at its next cycle.</summary>
    private bool SwitchedOff(EntityUid pump)
    {
        return TryComp<GasPressurePumpComponent>(pump, out var pressure) && !pressure.Enabled
            || TryComp<GasVolumePumpComponent>(pump, out var volume) && !volume.Enabled;
    }

    private void OnExamined(Entity<WGPumpFlowComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !Transform(ent).Anchored || !TryGetFlow(ent, out var rate, out var emptying))
            return;

        // Under the line that says what it is set to.
        using (args.PushGroup(nameof(WGPumpFlowSystem), -1))
        {
            if (rate < Trickle)
            {
                args.PushMarkup(Loc.GetString(IdleText(ent.Comp.Idle)));
                return;
            }

            args.PushMarkup(Loc.GetString("wg-pump-flow-moving", ("rate", rate < 10f ? MathF.Round(rate, 1) : MathF.Round(rate))));
            if (emptying)
                args.PushMarkup(Loc.GetString("wg-pump-flow-emptying"));
        }
    }

    private static string IdleText(WGPumpIdle idle)
    {
        return idle switch
        {
            WGPumpIdle.AtPressure => "wg-pump-flow-at-pressure",
            WGPumpIdle.NoGas => "wg-pump-flow-no-gas",
            WGPumpIdle.Blocked => "wg-pump-flow-blocked",
            _ => "wg-pump-flow-little",
        };
    }
}
