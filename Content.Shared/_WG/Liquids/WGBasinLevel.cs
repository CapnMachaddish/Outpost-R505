using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;

namespace Content.Shared._WG.Liquids;

/// <summary>One reagent unit covers a square metre to a depth of one millimetre.</summary>
public sealed class WGBasinLevel
{
    // Deepest first. The number of distinct tile depths is normally one or two.
    private readonly List<(int Depth, int Count)> _steps = new();

    /// <summary>A flat bed has no shelves that can run dry before the basin empties.</summary>
    public bool Uniform => _steps.Count <= 1;

    /// <summary>Register one bed tile during discovery.</summary>
    public void Add(int depth)
    {
        var i = 0;
        while (i < _steps.Count && _steps[i].Depth > depth)
            i++;
        if (i < _steps.Count && _steps[i].Depth == depth)
            _steps[i] = (depth, _steps[i].Count + 1);
        else
            _steps.Insert(i, (depth, 1));
    }

    /// <summary>Detach a tile when a grid split moves part of the reservoir.</summary>
    public void Remove(int depth)
    {
        for (var i = 0; i < _steps.Count; i++)
        {
            if (_steps[i].Depth != depth)
                continue;
            if (_steps[i].Count == 1)
                _steps.RemoveAt(i);
            else
                _steps[i] = (depth, _steps[i].Count - 1);
            return;
        }
    }

    /// <summary>Subtract the volume below an intake, even if the visible waterline has not updated yet.</summary>
    public FixedPoint2 AvailableAbove(int intakeDepth, FixedPoint2 volume)
    {
        if (Uniform)
            return volume;

        var available = (long) volume.Value;
        foreach (var (depth, count) in _steps)
        {
            if (depth <= intakeDepth)
                break;
            available -= 100L * count * (depth - intakeDepth);
            if (available <= 0)
                return FixedPoint2.Zero;
        }
        return FixedPoint2.FromCents((int) available);
    }

    /// <summary>Fill each shelf up to the next one, retaining fractional units until the final division.</summary>
    public double Surface(FixedPoint2 volume)
    {
        var left = (long) volume.Value;
        var area = 0;
        for (var i = 0; i < _steps.Count; i++)
        {
            var (depth, count) = _steps[i];
            area += count;
            var next = i + 1 < _steps.Count ? _steps[i + 1].Depth : 0;
            var layer = 100L * area * (depth - next);
            if (left <= layer)
                return (left / (100d * area) - depth) / 1000d;
            left -= layer;
        }
        return 0d;
    }
}

/// <summary>Server-side transfer request for a finite surface instead of tapping an infinite tile.</summary>
[ByRefEvent]
public record struct WGBasinTransferEvent(Entity<RefillableSolutionComponent> Vessel, EntityUid User, TileRef Tile)
{
    public bool Handled;
}
