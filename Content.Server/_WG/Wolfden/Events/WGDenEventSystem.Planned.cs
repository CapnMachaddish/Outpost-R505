using System.Linq;
using Content.Server._WG.Shards;
using Content.Server._WG.WolfWeather;
using Content.Shared._WG.WolfWeather;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Events;

/// <summary>An event that staff have set down for later.</summary>
/// <param name="Shard">Null for every zone with people in it by then, or for the hub.</param>
/// <param name="InHub">Whether it is for the hub, whichever that is by then.</param>
/// <param name="Missed">Its time came and it could not begin. It stays on the list for staff to see.</param>
public sealed record WGDenPlannedEvent(Guid Id, WGDenEventPrototype Event, WGShard? Shard, TimeSpan At, bool InHub = false, bool Missed = false);

/// <summary>What gamemasters plan ahead, and what they say into a zone.</summary>
public sealed partial class WGDenEventSystem
{
    [Dependency] private WolfWeatherSystem _sky = default!;

    private readonly List<WGDenPlannedEvent> _planned = new();

    /// <summary>What is set down for later, until the server stops.</summary>
    public IReadOnlyList<WGDenPlannedEvent> Planned => _planned;

    /// <summary>False if it can never happen there.</summary>
    public bool Plan(WGDenEventPrototype one, WGShard? shard, TimeSpan after)
    {
        var inHub = shard?.Map is { } map && map == _den.HubMap;
        if (shard != null && (!CanBe(one, shard) || inHub && one.Tone == WGDenTone.Dangerous))
            return false;

        _planned.Add(new WGDenPlannedEvent(Guid.NewGuid(), one, inHub ? null : shard, _timing.CurTime + after, inHub));
        _planned.Sort((a, b) => a.At.CompareTo(b.At));
        return true;
    }

    /// <summary>False if it is over or was never planned.</summary>
    public bool Forget(Guid id) => _planned.RemoveAll(planned => planned.Id == id) > 0;

    /// <summary>Begins an event in a zone, or everywhere somebody is. Gives the number of zones it begins in.</summary>
    public int BeginIn(WGDenEventPrototype one, WGShard? shard)
    {
        return (shard != null ? new List<WGShard> { shard } : _shards.Shards.ToList()).Count(there => Begin(there, one));
    }

    public int CountPlayers(WGShard shard) => Players(shard).Count;

    /// <summary>When something happens in a zone by itself the next time, or null if nobody is there.</summary>
    public TimeSpan? NextIn(WGShard shard) => _next.TryGetValue(shard, out var due) ? due : null;

    /// <summary>Every zone somebody is in now, or only the one that is named.</summary>
    public List<WGShard> Zones(WGShard? only = null)
    {
        return only != null ? new List<WGShard> { only } : _shards.Shards.Where(shard => _shards.IsOpen(shard) && CountPlayers(shard) > 0).ToList();
    }

    /// <summary>Changes the weather in a zone, or everywhere somebody is. Gives the number of zones.</summary>
    /// <param name="weather">Null clears it.</param>
    public int SetWeather(WGShard? shard, ProtoId<WolfWeatherPrototype>? weather, TimeSpan lasts)
    {
        var maps = Zones(shard).Select(there => there.Map).OfType<EntityUid>().ToList();
        maps.ForEach(map => _sky.SetWeather(map, weather, lasts));
        return maps.Count;
    }

    /// <summary>
    /// Ends the events in a zone. What came with them goes once nobody is near, as it does by itself. Gives how many things
    /// those are. Weather isn't one of them.
    /// </summary>
    public int EndIn(WGShard shard)
    {
        var count = 0;
        var query = EntityQueryEnumerator<WGDenEventThingComponent, TransformComponent>();
        while (query.MoveNext(out _, out var thing, out var xform))
        {
            if (shard.Map == null || xform.MapUid != shard.Map || thing.Until <= _timing.CurTime)
                continue;

            thing.Until = TimeSpan.Zero;
            count++;
        }

        return count;
    }

    /// <summary>Everybody in a zone hears words from nowhere. Gives how many they are.</summary>
    public int Say(WGShard shard, string words)
    {
        var players = Players(shard);
        foreach (var player in players)
        {
            _popup.PopupEntity(words, player.AttachedEntity!.Value, player.AttachedEntity.Value, PopupType.Large);
        }

        return players.Count;
    }

    private void BeginPlanned()
    {
        foreach (var planned in _planned.Where(planned => !planned.Missed && planned.At <= _timing.CurTime).ToList())
        {
            var shard = planned.Shard;
            var gone = planned.InHub && !(_den.HubMap is { } hub && _shards.TryGetShard(hub, out shard));
            var zones = gone ? 0 : BeginIn(planned.Event, shard);
            Log.Info($"The planned {planned.Event.ID} begins in {zones} zones.");
            if (zones > 0)
                _planned.Remove(planned);
            else
                _planned[_planned.IndexOf(planned)] = planned with { Missed = true };
        }
    }
}
