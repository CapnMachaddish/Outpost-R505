using System.Linq;
using System.Net;

namespace Content.Server._WG.JoinSteps;

/// <summary>
/// Follows the engine's own limit on joins in a row from one address, which it enforces without a log line. Refused
/// tries never get here, so this knows when an address reaches the limit, not how far past it is.
/// </summary>
public sealed class RapidJoinWatch
{
    private readonly Dictionary<IPAddress, int> _joins = new();
    private TimeSpan _lastDecay;

    /// <summary>Counts an accepted join. True when it was the last one the engine accepts for now.</summary>
    /// <param name="max">Joins in a row the engine accepts.</param>
    /// <param name="window">How often the engine forgets some of them.</param>
    /// <param name="decay">How many it forgets each time.</param>
    public bool Count(IPAddress address, TimeSpan now, int max, TimeSpan window, int decay)
    {
        Forget(now, window, decay);

        var joins = _joins.GetValueOrDefault(address) + 1;
        _joins[address] = joins;
        return max > 0 && joins == max;
    }

    private void Forget(TimeSpan now, TimeSpan window, int decay)
    {
        if (window <= TimeSpan.Zero || decay <= 0)
            return;

        var windows = (int) ((now - _lastDecay) / window);
        if (windows <= 0)
            return;

        _lastDecay += window * windows;
        foreach (var address in _joins.Keys.ToList())
        {
            var left = _joins[address] - (long) windows * decay;
            if (left > 0)
                _joins[address] = (int) left;
            else
                _joins.Remove(address);
        }
    }
}
