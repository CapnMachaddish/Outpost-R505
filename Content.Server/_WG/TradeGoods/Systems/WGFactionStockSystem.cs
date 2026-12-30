using System.Linq;
using Content.Server._NF.Market.Systems;
using Content.Server._NF.Shipyard.Components;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Contracts;
using Content.Server._WG.Remade.Gifts;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Lathe;
using Content.Server.Station.Systems;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Lathe;
using Content.Shared.Localizations;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.TradeGoods.Systems;

/// <summary>
/// A faction station keeps a share of the materials sold at its pallets for its ship vouchers. The seller was paid for
/// them, so the share is a count on the station (<see cref="WGFactionStockComponent"/>) and never becomes material: a
/// lathe there that starts a voucher spends it before its own stock. A started print is never refunded, so no part of the
/// count can come back as sheets.
/// </summary>
public sealed partial class WGFactionStockSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private LatheSystem _lathe = default!;
    [Dependency] private MarketSystem _shelf = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private SharedMaterialStorageSystem _storage = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private WGTradeMarketSystem _market = default!;

    /// <summary>Recipes that may draw on the stock, worked out on first use.</summary>
    private HashSet<ProtoId<LatheRecipePrototype>>? _vouchers;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPalletSaleEvent>(OnSale);
        SubscribeLocalEvent<OreSiloComponent, ExaminedEvent>(OnSiloExamined);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _vouchers = null);
    }

    /// <summary>Whether a recipe makes a ship voucher that is worth nothing to anyone but a shipyard.</summary>
    public bool IsShipVoucher(ProtoId<LatheRecipePrototype> recipe)
    {
        _vouchers ??= _proto.EnumeratePrototypes<LatheRecipePrototype>()
            .Where(MakesWorthlessVoucher)
            .Select(voucher => new ProtoId<LatheRecipePrototype>(voucher.ID))
            .ToHashSet();
        return _vouchers.Contains(recipe);
    }

    /// <summary>A voucher that sold, or gave materials when recycled or put in a silo, would turn the stock into money.</summary>
    private bool MakesWorthlessVoucher(LatheRecipePrototype recipe)
    {
        return recipe.Result is { } result
               && recipe.MaterialResult.Count == 0
               && recipe.ResultReagents == null
               && _proto.TryIndex(result, out var product)
               && product.HasComp<ShipyardVoucherComponent>(Factory)
               && product.HasComp<CargoSellBlacklistComponent>(Factory)
               && !product.HasComp<PhysicalCompositionComponent>(Factory)
               && _pricing.GetEstimatedPrice(product) <= 0;
    }

    /// <summary>A copy of the stock a lathe's station holds, empty if it holds none.</summary>
    public Dictionary<ProtoId<MaterialPrototype>, int> Stock(EntityUid lathe)
    {
        return StockOf(lathe) is { } stock
            ? new Dictionary<ProtoId<MaterialPrototype>, int>(stock.Comp.Materials)
            : new Dictionary<ProtoId<MaterialPrototype>, int>();
    }

    /// <summary>How much of a material a lathe's station can put toward a recipe: nothing unless it makes a ship voucher.</summary>
    public int Available(EntityUid lathe, LatheRecipePrototype recipe, ProtoId<MaterialPrototype> material)
    {
        return IsShipVoucher(recipe.ID) && StockOf(lathe) is { } stock ? stock.Comp.Materials.GetValueOrDefault(material) : 0;
    }

    /// <summary>
    /// Spends stock on a print that is starting, and returns how much of the material it covered. Call
    /// <see cref="RefreshOthers"/> once the whole print is paid for.
    /// </summary>
    public int Draw(EntityUid lathe, LatheRecipePrototype recipe, ProtoId<MaterialPrototype> material, int needed)
    {
        var drawn = Math.Min(needed, Available(lathe, recipe, material));
        if (drawn <= 0 || StockOf(lathe) is not { } stock)
            return 0;

        var left = stock.Comp.Materials[material] - drawn;
        if (left > 0)
            stock.Comp.Materials[material] = left;
        else
            stock.Comp.Materials.Remove(material);

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(lathe):lathe} spent {drawn} of {material.Id} from faction stock on {recipe.ID}");
        return drawn;
    }

    private Entity<WGFactionStockComponent>? StockOf(EntityUid uid)
    {
        if (_station.GetOwningStation(uid) is not { } station || !TryComp<WGFactionStockComponent>(station, out var stock))
            return null;

        return new Entity<WGFactionStockComponent>(station, stock);
    }

    private void OnSale(ref WGPalletSaleEvent args)
    {
        if (_station.GetOwningStation(args.Grid) is not { } station || !_contracts.HousesFaction(station))
            return;

        var profile = _market.Profile(null);
        var share = Math.Clamp(profile.FactionStockShare, 0f, 1f);
        var wanted = VoucherMaterials(station);

        // Summed over the sale, so a pile of small stacks doesn't lose a unit to rounding on each.
        var sold = new Dictionary<string, (int Units, Dictionary<ProtoId<MaterialPrototype>, int> Makeup)>();
        foreach (var uid in args.Goods)
        {
            if (!TryComp<StackComponent>(uid, out var stack)
                || StockGood(stack, profile) is not { } good
                || HasComp<WGNoResaleComponent>(uid)
                || !TryComp<PhysicalCompositionComponent>(uid, out var composition))
                continue;

            var makeup = new Dictionary<ProtoId<MaterialPrototype>, int>();
            foreach (var (id, volume) in composition.MaterialComposition)
            {
                ProtoId<MaterialPrototype> raw = id;
                var material = profile.FactionStockOres.GetValueOrDefault(raw, raw);
                if (wanted.Contains(material))
                    makeup[material] = makeup.GetValueOrDefault(material) + volume;
            }

            // What no lathe here can put in a voucher stays on the shelf.
            if (makeup.Count > 0)
                sold[good] = (sold.GetValueOrDefault(good).Units + stack.Count, makeup);
        }

        var total = 0;
        foreach (var (good, (units, makeup)) in sold)
        {
            var kept = (int) (units * share);
            if (kept <= 0)
                continue;

            var stock = EnsureComp<WGFactionStockComponent>(station);
            foreach (var (material, volume) in makeup)
            {
                stock.Materials[material] = stock.Materials.GetValueOrDefault(material) + volume * kept;
            }

            _shelf.WgKeepSold(station, good, kept);
            total += kept;
        }

        if (total <= 0)
            return;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(station):station} kept {total} units of material sold there for its ship vouchers");
        RefreshLathes(station);
    }

    /// <summary>The single-unit prototype of a stack a faction keeps a share of, or null for one it leaves alone.</summary>
    private string? StockGood(StackComponent stack, WGTradeMarketPrototype profile)
    {
        if (_shelf.WgGood(stack) is { } good)
            return good;

        return _proto.TryIndex<StackPrototype>(stack.StackTypeId, out var proto) && profile.FactionStockGoods.Contains(proto.Spawn)
            ? proto.Spawn.Id
            : null;
    }

    /// <summary>The materials in the ship vouchers a station's lathes can print, researched or not.</summary>
    private HashSet<ProtoId<MaterialPrototype>> VoucherMaterials(EntityUid station)
    {
        var materials = new HashSet<ProtoId<MaterialPrototype>>();
        var lathes = AllEntityQuery<LatheComponent, TransformComponent>();
        while (lathes.MoveNext(out var uid, out var lathe, out var xform))
        {
            if (_station.GetOwningStation(uid, xform) != station)
                continue;

            foreach (var recipe in _lathe.GetAvailableRecipes(uid, lathe, true))
            {
                if (IsShipVoucher(recipe))
                    materials.UnionWith(_proto.Index(recipe).Materials.Keys);
            }
        }

        return materials;
    }

    /// <summary>Shows the stock a lathe has just spent in the windows of the other lathes on its station.</summary>
    public void RefreshOthers(EntityUid lathe)
    {
        if (StockOf(lathe) is { } stock)
            RefreshLathes(stock, lathe);
    }

    /// <summary>Open lathe windows on a station show what its stock can pay for.</summary>
    private void RefreshLathes(EntityUid station, EntityUid? except = null)
    {
        var lathes = AllEntityQuery<LatheComponent, TransformComponent>();
        while (lathes.MoveNext(out var uid, out var lathe, out var xform))
        {
            if (uid != except && _station.GetOwningStation(uid, xform) == station)
                _lathe.UpdateUserInterfaceState(uid, lathe);
        }
    }

    private void OnSiloExamined(Entity<OreSiloComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || StockOf(ent) is not { } stock)
            return;

        var lines = new List<string>();
        foreach (var (id, amount) in stock.Comp.Materials.OrderByDescending(pair => pair.Value))
        {
            if (!_proto.TryIndex(id, out var material))
                continue;

            lines.Add(Loc.GetString("wg-trade-faction-stock-item",
                ("amount", amount / Math.Max(_storage.GetSheetVolume(material), 1)),
                ("unit", Loc.GetString(material.Unit)),
                ("material", Loc.GetString(material.Name))));
        }

        if (lines.Count > 0)
            args.PushMarkup(Loc.GetString("wg-trade-faction-stock", ("materials", ContentLocalizationManager.FormatList(lines))));
    }
}
