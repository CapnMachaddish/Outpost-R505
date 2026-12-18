using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Tells which activity of its routine a mob is in.</summary>
public sealed partial class MobRoutineSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>The mob's current activity. False when it has no routine.</summary>
    public bool TryGetActivity(EntityUid uid, out MobRoutineActivity activity)
    {
        activity = default;
        if (!TryComp<MobRoutineComponent>(uid, out var routine) || routine.Cycle.Count == 0)
            return false;

        var total = 0d;
        foreach (var step in routine.Cycle)
        {
            total += Math.Max(0f, step.Minutes) * 60d;
        }

        if (total <= 0d)
            return false;

        routine.Offset ??= TimeSpan.FromSeconds(_random.NextDouble() * total);
        var at = (_timing.CurTime + routine.Offset.Value).TotalSeconds % total;
        foreach (var step in routine.Cycle)
        {
            at -= Math.Max(0f, step.Minutes) * 60d;
            if (at >= 0d)
                continue;

            activity = step.Activity;
            return true;
        }

        activity = routine.Cycle[^1].Activity;
        return true;
    }
}
