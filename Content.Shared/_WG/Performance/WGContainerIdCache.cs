using System.Collections.Concurrent;

namespace Content.Shared._WG.Performance;

/// <summary>Container IDs of one prefix by the name after it, so a lookup on a hot path builds no string.</summary>
public sealed class WGContainerIdCache
{
    private readonly ConcurrentDictionary<string, string> _ids = new();
    private readonly string _prefix;

    public WGContainerIdCache(string prefix)
    {
        _prefix = prefix;
    }

    /// <summary>The prefix followed by the name.</summary>
    public string Get(string? name)
    {
        if (name == null)
            return _prefix;

        return _ids.TryGetValue(name, out var id) ? id : _ids.GetOrAdd(name, _prefix + name);
    }
}
