using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Boards;
using Content.Shared._WG.Wolfden;
using Robust.Shared.Configuration;

namespace Content.Server._WG.Wolfden.Boards;

/// <summary>The staff's page about the shops in the hub: what is on the shelves, and what the keepers still buy.</summary>
public sealed partial class WGDenTradeBoardSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGBoardSystem _boards = default!;
    [Dependency] private WGDenShopSystem _shops = default!;

    private const string Fill = "fill";
    private const string Hungry = "hungry";

    public override void Initialize()
    {
        base.Initialize();
        _boards.Add("den-2-trade", Draw, Act);
    }


    private WGBoard? Draw()
    {
        if (!_cfg.GetCVar(WGDenCVars.Enabled))
            return null;

        var board = new WGBoard("den-2-trade", Loc.GetString("wg-den-board-trade"), Loc.GetString("wg-den-board-trade-help"));
        var keepers = new WGBoardTable("keepers", Loc.GetString("wg-den-board-keepers"),
            new List<string> { Loc.GetString("wg-den-board-keeper"), Loc.GetString("wg-den-board-sorts"), Loc.GetString("wg-den-board-goods"), Loc.GetString("wg-den-board-wants") });
        var goods = new WGBoardTable("goods", Loc.GetString("wg-den-board-shelves"),
            new List<string> { Loc.GetString("wg-den-board-keeper"), Loc.GetString("wg-den-board-item"), Loc.GetString("wg-den-board-there"), Loc.GetString("wg-den-board-price") });
        foreach (var keeper in _shops.Keepers())
        {
            var id = $"{GetNetEntity(keeper.Owner)}";
            var name = _shops.NameOf(keeper);
            var stock = _shops.Goods(keeper);
            var actions = _shops.Buys(keeper) ? new List<string> { Fill, Hungry } : new List<string> { Fill };
            keepers.Rows.Add(new WGBoardRow(id, new List<string> { name, $"{stock.Count}", $"{stock.Sum(one => one.Left)}", _shops.Wants(keeper) }, actions));
            foreach (var entry in stock)
            {
                goods.Rows.Add(new WGBoardRow($"{id}/{entry.Item}", new List<string> { name, entry.Name, $"{entry.Left}", $"{entry.Price}" }, new List<string>()));
            }
        }

        board.Tables.Add(keepers);
        board.Tables.Add(goods);
        board.Actions.Add(new WGBoardAction(Fill, Loc.GetString("wg-den-board-fill"), Loc.GetString("wg-den-board-fill-help")) { OnRow = true });
        board.Actions.Add(new WGBoardAction(Hungry, Loc.GetString("wg-den-board-hungry"), Loc.GetString("wg-den-board-hungry-help")) { OnRow = true });
        return board;
    }

    private Task<WGBoardAnswer> Act(WGBoardWish wish)
    {
        var found = _shops.Keepers().FindIndex(keeper => $"{GetNetEntity(keeper.Owner)}" == wish.Row);
        if (found < 0)
            return Task.FromResult(new WGBoardAnswer(false, Loc.GetString("wg-board-no-row")));

        var keeper = _shops.Keepers()[found];
        switch (wish.Action)
        {
            case Fill:
                _shops.Fill(keeper);
                return Task.FromResult(new WGBoardAnswer(true, Loc.GetString("wg-den-board-filled", ("name", Name(keeper)))));
            case Hungry when _shops.BuyAgain(keeper):
                return Task.FromResult(new WGBoardAnswer(true, Loc.GetString("wg-den-board-is-hungry", ("name", Name(keeper)))));
            default:
                return Task.FromResult(new WGBoardAnswer(false, Loc.GetString("wg-board-unknown")));
        }
    }
}
