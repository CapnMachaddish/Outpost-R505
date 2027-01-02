using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Boards;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Wolfden.Homes;
using Content.Shared._WG.Wolfden;
using Content.Shared.Ghost;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Wolfden.Boards;

/// <summary>The staff's page about who is where, and whose the homes are.</summary>
public sealed partial class WGDenPeopleBoardSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private WGBoardSystem _boards = default!;
    [Dependency] private WGDenHomeSystem _homes = default!;
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private WGGateSystem _gates = default!;
    [Dependency] private WGShardSystem _shards = default!;

    private const string ToHub = "to-hub";
    private const string ToHome = "to-home";
    private const string ToPlayer = "to-player";
    private const string Give = "give";
    private const string Anew = "anew";
    private const string Delete = "delete";

    public override void Initialize()
    {
        base.Initialize();
        _boards.Add("den-3-people", Draw, Act);
    }

    private WGBoard? Draw()
    {
        if (!_cfg.GetCVar(WGDenCVars.Enabled))
            return null;

        var board = new WGBoard("den-3-people", Loc.GetString("wg-den-board-people"), Loc.GetString("wg-den-board-people-help"));
        var people = new WGBoardTable("people", Loc.GetString("wg-den-board-here"),
            new List<string> { Loc.GetString("wg-den-board-player"), Loc.GetString("wg-den-board-character"), Loc.GetString("wg-den-board-where"), Loc.GetString("wg-den-board-heads"), Loc.GetString("wg-den-board-thinks") });
        foreach (var player in _players.Sessions.OrderBy(player => player.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (player.AttachedEntity is not { } body)
                continue;

            var ghost = HasComp<GhostComponent>(body);
            var where = Transform(body).MapUid is { } map && _shards.TryGetShard(map, out var shard) ? _homes.NameOf(shard) : Loc.GetString("wg-den-board-nowhere");
            var heads = _homes.HeadOf(player.UserId) is { } home ? _homes.NameOf(home) : Loc.GetString("wg-den-board-no-home");
            var thinks = ghost ? "" : _gates.ThoughtOf(body)?.ID ?? "";
            people.Rows.Add(new WGBoardRow($"{player.UserId.UserId}", new List<string> { player.Name, Name(body), where, heads, thinks }, ghost ? new List<string>() : new List<string> { ToHub, ToHome, ToPlayer }));
        }

        var homes = new WGBoardTable("homes", Loc.GetString("wg-den-board-homes"),
            new List<string> { Loc.GetString("wg-den-board-home"), Loc.GetString("wg-den-board-owner"), Loc.GetString("wg-den-board-lives"), Loc.GetString("wg-den-board-door"), Loc.GetString("wg-den-board-land"),
                Loc.GetString("wg-den-board-visited"), Loc.GetString("wg-den-board-due"), Loc.GetString("wg-den-board-state") });
        foreach (var (shard, home) in _homes.All().OrderByDescending(one => one.Home.Visited))
        {
            var lives = string.Join(", ", home.Members.Values.Select(member => member.Name).Prepend(home.OwnerName));
            var due = home.Due == DateTime.MaxValue ? "" : $"{home.Due:yyyy-MM-dd HH:mm} UTC";
            homes.Rows.Add(new WGBoardRow($"{shard.Id}", new List<string>
            {
                _homes.NameOf(shard), home.OwnerName, lives, Loc.GetString($"wg-den-door-{home.Door.ToString().ToLowerInvariant()}"), home.Shape, $"{home.Visited:yyyy-MM-dd HH:mm} UTC", due, $"{shard.State}",
            }, new List<string> { Give, Anew, Delete }));
        }

        board.Tables.Add(people);
        board.Tables.Add(homes);
        board.Actions.Add(new WGBoardAction(ToHub, Loc.GetString("wg-den-board-to-hub"), Loc.GetString("wg-den-board-to-hub-help")) { OnRow = true });
        board.Actions.Add(new WGBoardAction(ToHome, Loc.GetString("wg-den-board-to-home"), Loc.GetString("wg-den-board-to-home-help")) { OnRow = true });
        board.Actions.Add(new WGBoardAction(ToPlayer, Loc.GetString("wg-den-board-to-player"), Loc.GetString("wg-den-board-to-player-help"))
        {
            OnRow = true,
            Fields = new List<WGBoardField> { new("player", Loc.GetString("wg-den-board-player"), WGBoardKind.Text) },
        });
        board.Actions.Add(new WGBoardAction(Give, Loc.GetString("wg-den-board-give"), Loc.GetString("wg-den-board-give-help"))
        {
            OnRow = true,
            Fields = new List<WGBoardField> { new("player", Loc.GetString("wg-den-board-player"), WGBoardKind.Text) },
            Warning = Loc.GetString("wg-den-board-give-warning"),
        });
        board.Actions.Add(new WGBoardAction(Anew, Loc.GetString("wg-den-board-anew"), Loc.GetString("wg-den-board-anew-help")) { OnRow = true, Warning = Loc.GetString("wg-den-board-anew-warning") });
        board.Actions.Add(new WGBoardAction(Delete, Loc.GetString("wg-den-board-delete"), Loc.GetString("wg-den-board-delete-help")) { OnRow = true, Warning = Loc.GetString("wg-den-board-delete-warning") });
        return board;
    }

    private Task<WGBoardAnswer> Act(WGBoardWish wish)
    {
        var said = Guid.TryParse(wish.Row, out var id) ? wish.Action is ToHub or ToHome or ToPlayer ? Move(wish, id) : Change(wish, id) : "wg-board-no-row";
        return Task.FromResult(new WGBoardAnswer(said == "wg-den-board-done", Loc.GetString(said)) { Changed = said == "wg-den-board-home-waits" });
    }

    private string Move(WGBoardWish wish, Guid user)
    {
        if (!_players.TryGetSessionById(new NetUserId(user), out var player) || player.AttachedEntity is not { } body || HasComp<GhostComponent>(body))
            return "wg-board-no-row";

        switch (wish.Action)
        {
            case ToHub:
                return _homes.BringToHub(body) ? "wg-den-board-done" : "wg-den-board-not-now";
            case ToHome:
                return _homes.BringHome(body, player.UserId) ? "wg-den-board-done" : "wg-den-board-home-waits";
            default:
                if (!_players.TryGetSessionByUsername(wish.Text("player"), out var other) || other.AttachedEntity is not { } there || there == body)
                    return "wg-den-board-no-player";
                return _homes.BringTo(body, there) ? "wg-den-board-done" : "wg-den-board-not-now";
        }
    }

    private string Change(WGBoardWish wish, Guid id)
    {
        if (!_shards.TryGetShard(id, out var shard))
            return "wg-board-no-row";

        return wish.Action switch
        {
            Give => _homes.GiveAway(shard, wish.Text("player")) ? "wg-den-board-done" : "wg-den-board-give-refused",
            Anew => _homes.DueNow(shard) ? "wg-den-board-done" : "wg-den-board-not-now",
            Delete => _homes.Remove(shard) ? "wg-den-board-done" : "wg-den-board-delete-refused",
            _ => "wg-board-unknown",
        };
    }
}
