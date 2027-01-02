using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Boards;
using Content.Server._WG.Traders;
using Content.Shared._WG.Traders;
using Content.Shared._WG.Wolfden;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Boards;

/// <summary>The staff's page about the shops in the hub: what is on the shelves, and what the keepers still buy.</summary>
public sealed partial class WGDenTradeBoardSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private TraderBuyerSystem _buyers = default!;
    [Dependency] private TraderShopSystem _shops = default!;
    [Dependency] private WGBoardSystem _boards = default!;
    [Dependency] private WGDenSystem _den = default!;

    private const string Fill = "fill";
    private const string Hungry = "hungry";

    public override void Initialize()
    {
        base.Initialize();
        _boards.Add("den-2-trade", Draw, Act);
    }

    private IEnumerable<(EntityUid Uid, TraderShopComponent Shop)> Keepers()
    {
        var query = EntityQueryEnumerator<TraderShelfComponent, TraderShopComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var shop, out var xform))
        {
            if (_den.HubMap is { } hub && xform.MapUid == hub)
                yield return (uid, shop);
        }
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
        foreach (var (uid, shop) in Keepers().OrderBy(keeper => keeper.Uid.Id))
        {
            // Two of them may have the same name, so each has its number with it.
            var name = $"{Name(uid)} ({GetNetEntity(uid)})";
            var stock = _shops.GetStock((uid, shop));
            var left = shop.Limited ?? new Dictionary<string, int>();
            var actions = new List<string> { Fill };
            var wants = "";
            if (TryComp<TraderBuyerComponent>(uid, out var buyer))
            {
                actions.Add(Hungry);
                wants = string.Join(", ", _buyers.Needs((uid, buyer)).Select(need => Loc.GetString("wg-den-board-want", ("name", Loc.GetString(need.Want.Name)), ("more", $"{need.More}"))));
            }

            keepers.Rows.Add(new WGBoardRow($"{GetNetEntity(uid)}", new List<string> { name, $"{stock.Count}", $"{left.Values.Sum()}", wants }, actions));
            foreach (var entry in stock)
            {
                var item = _proto.TryIndex<EntityPrototype>(entry.Item, out var proto) ? proto.Name : entry.Item;
                goods.Rows.Add(new WGBoardRow($"{GetNetEntity(uid)}/{entry.Item}", new List<string> { name, item, $"{left.GetValueOrDefault(entry.Item)}", $"{entry.Price}" }, new List<string>()));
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
        var (uid, shop) = Keepers().FirstOrDefault(keeper => $"{GetNetEntity(keeper.Uid)}" == wish.Row);
        if (shop == null)
            return Task.FromResult(new WGBoardAnswer(false, Loc.GetString("wg-board-no-row")));

        switch (wish.Action)
        {
            case Fill:
                _shops.FillShelves((uid, shop));
                return Task.FromResult(new WGBoardAnswer(true, Loc.GetString("wg-den-board-filled", ("name", Name(uid)))));
            case Hungry when TryComp<TraderBuyerComponent>(uid, out var buyer):
                _buyers.UseAll((uid, buyer));
                return Task.FromResult(new WGBoardAnswer(true, Loc.GetString("wg-den-board-is-hungry", ("name", Name(uid)))));
            default:
                return Task.FromResult(new WGBoardAnswer(false, Loc.GetString("wg-board-unknown")));
        }
    }
}
