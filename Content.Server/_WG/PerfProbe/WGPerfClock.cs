namespace Content.Server._WG.PerfProbe;

/// <summary>How long the ticks of one stretch took: their spread, how many ran over budget, and counts by length.</summary>
public sealed record WGPerfTicks(int Measured, double Min, double Avg, double P95, double Max, int Over, int[][] Bins);

/// <summary>
/// Gathers tick lengths and sums them up when a stretch closes. The bins have fixed edges, so stretches can be added
/// together later without losing what a percentile needs.
/// </summary>
public sealed class WGPerfClock
{
    /// <summary>Upper edge of each bin in milliseconds; one more bin past the last holds everything longer.</summary>
    public static readonly double[] EdgesMs = BuildEdges();

    private readonly List<double> _ticks = new(64);
    private readonly int[] _bins = new int[EdgesMs.Length + 1];
    private int _over;

    /// <summary>One tick that took <paramref name="ms"/>, against a budget of <paramref name="budgetMs"/>.</summary>
    public void Tick(double ms, double budgetMs)
    {
        _ticks.Add(ms);
        _bins[BinOf(ms)]++;
        if (ms > budgetMs)
            _over++;
    }

    /// <summary>Sums up the ticks since the last close and starts over; null when none were measured.</summary>
    public WGPerfTicks? Close()
    {
        if (_ticks.Count == 0)
            return null;

        _ticks.Sort();
        var sum = 0.0;
        foreach (var ms in _ticks)
        {
            sum += ms;
        }

        var bins = new List<int[]>();
        for (var i = 0; i < _bins.Length; i++)
        {
            if (_bins[i] > 0)
                bins.Add([i, _bins[i]]);
        }

        var p95 = _ticks[(int) Math.Ceiling(_ticks.Count * 0.95) - 1];
        var result = new WGPerfTicks(_ticks.Count, _ticks[0], sum / _ticks.Count, p95, _ticks[^1], _over, bins.ToArray());

        _ticks.Clear();
        Array.Clear(_bins);
        _over = 0;
        return result;
    }

    /// <summary>The bin a tick of this length falls in.</summary>
    public static int BinOf(double ms)
    {
        var index = Array.BinarySearch(EdgesMs, ms);
        return index < 0 ? ~index : index;
    }

    private static double[] BuildEdges()
    {
        var edges = new List<double>();
        for (var ms = 1; ms <= 40; ms++)
        {
            edges.Add(ms);
        }

        edges.AddRange([45, 50, 60, 70, 80, 100, 125, 150, 200, 300, 500, 1000, 2000, 5000]);
        return edges.ToArray();
    }
}
