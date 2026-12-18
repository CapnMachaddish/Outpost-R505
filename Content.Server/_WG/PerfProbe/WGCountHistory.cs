namespace Content.Server._WG.PerfProbe;

/// <summary>Named counts marked once a minute for the last ten minutes, so a count now can be told from what it was.</summary>
public sealed class WGCountHistory
{
    /// <summary>Minutes the longer change reaches back.</summary>
    public const int Minutes = 10;

    private readonly List<Dictionary<string, int>> _marks = new();

    /// <summary>Marks the counts as they stand. Call once a minute.</summary>
    public void Mark(Dictionary<string, int> counts)
    {
        if (_marks.Count > Minutes)
            _marks.RemoveAt(0);
        _marks.Add(new Dictionary<string, int>(counts));
    }

    /// <summary>How much a count changed over the last whole minute.</summary>
    public int LastMinute(string id)
    {
        return _marks.Count < 2 ? 0 : _marks[^1].GetValueOrDefault(id) - _marks[^2].GetValueOrDefault(id);
    }

    /// <summary>How much a count has changed since the oldest mark, ten to eleven minutes ago once there are enough.</summary>
    public int SinceOldest(string id, int now)
    {
        return _marks.Count == 0 ? 0 : now - _marks[0].GetValueOrDefault(id);
    }

    /// <summary>Forgets every mark.</summary>
    public void Clear()
    {
        _marks.Clear();
    }
}
