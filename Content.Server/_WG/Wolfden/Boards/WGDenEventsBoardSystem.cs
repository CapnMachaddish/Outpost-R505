using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Boards;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden.Events;
using Content.Server._WG.Wolfden.Homes;
using Content.Server._WG.WolfWeather;
using Content.Shared._WG.WolfWeather;
using Content.Shared._WG.Wolfden;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfden.Boards;

/// <summary>The gamemaster's page: what can happen, where people are, and what is planned.</summary>
public sealed partial class WGDenEventsBoardSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGBoardSystem _boards = default!;
    [Dependency] private WGDenEventSystem _events = default!;
    [Dependency] private WGDenHomeSystem _homes = default!;
    [Dependency] private WGShardSystem _shards = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    private const string Begin = "begin";
    private const string Say = "say";
    private const string Weather = "weather";
    private const string Forget = "forget";

    /// <summary>Stands for every zone with people in it, and for no weather.</summary>
    private const string Everywhere = "everywhere";
    private const string Clear = "clear";

    private const int MostMinutes = 24 * 60;

    public override void Initialize()
    {
        base.Initialize();
        _boards.Add("den-4-events", Draw, Act);
    }

    private WGBoard? Draw()
    {
        if (!_cfg.GetCVar(WGDenCVars.Enabled))
            return null;

        var board = new WGBoard("den-4-events", Loc.GetString("wg-den-board-events"), Loc.GetString("wg-den-board-events-help"));
        var events = _proto.EnumeratePrototypes<WGDenEventPrototype>().OrderBy(one => one.Tone).ThenBy(one => one.ID, StringComparer.Ordinal).ToList();
        var open = _shards.Shards.Where(shard => _shards.IsOpen(shard) && _events.CountPlayers(shard) > 0).ToList();

        var zones = new WGBoardTable("zones", Loc.GetString("wg-den-board-zones"),
            new List<string> { Loc.GetString("wg-den-board-where"), Loc.GetString("wg-den-board-players"), Loc.GetString("wg-den-board-next"), Loc.GetString("wg-den-board-could") });
        foreach (var shard in open)
        {
            var next = _events.NextIn(shard) is { } due ? Minutes(due) : "";
            var could = string.Join(", ", _events.Fitting(shard).Select(one => Loc.GetString(one.Name)));
            zones.Rows.Add(new WGBoardRow($"{shard.Id}", new List<string> { _homes.NameOf(shard), $"{_events.CountPlayers(shard)}", next, could }, new List<string>()));
        }

        var planned = new WGBoardTable("planned", Loc.GetString("wg-den-board-planned"),
            new List<string> { Loc.GetString("wg-den-board-event"), Loc.GetString("wg-den-board-where"), Loc.GetString("wg-den-board-in") });
        foreach (var one in _events.Planned)
        {
            var where = one.InHub ? Loc.GetString("wg-den-board-hub") : one.Shard is { } shard ? _homes.NameOf(shard) : Loc.GetString("wg-den-board-everywhere");
            planned.Rows.Add(new WGBoardRow($"{one.Id}", new List<string> { Loc.GetString(one.Event.Name), where, one.Missed ? Loc.GetString("wg-den-board-missed") : Minutes(one.At) }, new List<string> { Forget }));
        }

        var list = new WGBoardTable("events", Loc.GetString("wg-den-board-all-events"),
            new List<string> { Loc.GetString("wg-den-board-event"), Loc.GetString("wg-den-board-tone"), Loc.GetString("wg-den-board-weight"), Loc.GetString("wg-den-board-says") });
        foreach (var one in events)
        {
            list.Rows.Add(new WGBoardRow(one.ID, new List<string> { Loc.GetString(one.Name), Tone(one.Tone), $"{one.Weight:0.##}", one.Says is { } says ? Loc.GetString(says) : "" }, new List<string>()));
        }

        board.Tables.Add(zones);
        board.Tables.Add(planned);
        board.Tables.Add(list);

        var where2 = open.ConvertAll(shard => new WGBoardChoice($"{shard.Id}", _homes.NameOf(shard)));
        where2.Insert(0, new WGBoardChoice(Everywhere, Loc.GetString("wg-den-board-everywhere")));
        var zone = new WGBoardField("zone", Loc.GetString("wg-den-board-where"), WGBoardKind.Choice) { Choices = where2, Default = Everywhere };
        var weathers = _proto.EnumeratePrototypes<WolfWeatherPrototype>().OrderBy(one => one.ID, StringComparer.Ordinal).Select(one => new WGBoardChoice(one.ID, one.ID)).ToList();
        weathers.Insert(0, new WGBoardChoice(Clear, Loc.GetString("wg-den-board-clear")));
        board.Actions.Add(new WGBoardAction(Begin, Loc.GetString("wg-den-board-begin"), Loc.GetString("wg-den-board-begin-help"))
        {
            Fields = new List<WGBoardField>
            {
                new("event", Loc.GetString("wg-den-board-event"), WGBoardKind.Choice) { Choices = events.ConvertAll(one => new WGBoardChoice(one.ID, $"{Loc.GetString(one.Name)} ({Tone(one.Tone)})")) },
                zone,
                new("minutes", Loc.GetString("wg-den-board-after"), WGBoardKind.Number) { Min = 0, Max = MostMinutes, Optional = true },
            },
        });
        board.Actions.Add(new WGBoardAction(Say, Loc.GetString("wg-den-board-say"), Loc.GetString("wg-den-board-say-help"))
        {
            Fields = new List<WGBoardField> { new("words", Loc.GetString("wg-den-board-words"), WGBoardKind.Text), zone },
        });
        board.Actions.Add(new WGBoardAction(Weather, Loc.GetString("wg-den-board-weather"), Loc.GetString("wg-den-board-weather-help"))
        {
            Fields = new List<WGBoardField>
            {
                new("weather", Loc.GetString("wg-den-board-weather"), WGBoardKind.Choice) { Choices = weathers },
                zone,
                new("minutes", Loc.GetString("wg-den-board-lasts"), WGBoardKind.Number) { Min = 1, Max = MostMinutes, Default = "15" },
            },
        });
        board.Actions.Add(new WGBoardAction(Forget, Loc.GetString("wg-den-board-forget"), Loc.GetString("wg-den-board-forget-help")) { OnRow = true });
        return board;
    }

    private Task<WGBoardAnswer> Act(WGBoardWish wish)
    {
        if (wish.Action == Forget)
            return Answer(Guid.TryParse(wish.Row, out var id) && _events.Forget(id), "wg-den-board-done");

        WGShard? shard = null;
        if (wish.Text("zone") != Everywhere && !(Guid.TryParse(wish.Text("zone"), out var zone) && _shards.TryGetShard(zone, out shard)))
            return Answer(false, "");

        var zones = shard != null ? new List<WGShard> { shard } : _shards.Shards.Where(there => _shards.IsOpen(there) && _events.CountPlayers(there) > 0).ToList();
        switch (wish.Action)
        {
            case Begin:
                var one = _proto.Index<WGDenEventPrototype>(wish.Text("event"));
                if (wish.Number("minutes") is var minutes and > 0)
                {
                    return Answer(_events.Plan(one, shard, TimeSpan.FromMinutes(minutes)), "wg-den-board-is-planned");
                }

                var begun = _events.BeginIn(one, shard);
                return Answer(begun > 0, one.Tone == WGDenTone.Dangerous ? "wg-den-board-asked" : "wg-den-board-begun", begun);
            case Say:
                var heard = zones.Sum(there => _events.Say(there, wish.Text("words")));
                return Answer(heard > 0, "wg-den-board-said", heard);
            case Weather:
                ProtoId<WolfWeatherPrototype>? weather = wish.Text("weather") is var id2 && id2 != Clear ? id2 : null;
                foreach (var map in zones.Select(there => there.Map).OfType<EntityUid>())
                {
                    _weather.SetWeather(map, weather, TimeSpan.FromMinutes(wish.Number("minutes")));
                }

                return Answer(zones.Count > 0, "wg-den-board-weathered", zones.Count);
            default:
                return Answer(false, "");
        }
    }

    private Task<WGBoardAnswer> Answer(bool done, string says, int count = 0)
    {
        return Task.FromResult(new WGBoardAnswer(done, done ? Loc.GetString(says, ("count", count)) : Loc.GetString("wg-den-board-nowhere-to")));
    }

    private string Minutes(TimeSpan at) => Loc.GetString("wg-den-board-minutes", ("minutes", $"{Math.Max(0, (at - _timing.CurTime).TotalMinutes):0}"));

    private string Tone(WGDenTone tone) => Loc.GetString($"wg-den-board-tone-{tone.ToString().ToLowerInvariant()}");
}
