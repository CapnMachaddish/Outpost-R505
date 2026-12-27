namespace Content.Shared._WG.ShipBody;

/// <summary>So many gestures at once, and then one more every few seconds.</summary>
public sealed class WGGestureBudget
{
    private double _spent;
    private TimeSpan _last;

    /// <summary>Takes a gesture's cost, or refuses when it isn't there.</summary>
    public bool TryTake(int cost, int budget, float refill, TimeSpan now)
    {
        var back = refill > 0f ? (now - _last).TotalSeconds / refill : double.PositiveInfinity;
        _spent = Math.Max(0.0, _spent - back);
        _last = now;
        if (_spent + cost > budget)
            return false;

        _spent += cost;
        return true;
    }
}
