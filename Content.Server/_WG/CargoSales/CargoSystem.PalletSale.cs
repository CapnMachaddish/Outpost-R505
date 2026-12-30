using Content.Server._WG.CargoSales;
using Content.Server._WG.Companies;
using Content.Server.Cargo.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Cargo;
using Robust.Shared.Player;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    /// <summary>Who pressed sell on the sale in progress.</summary>
    private EntityUid? _wgSeller;

    /// <summary>What the handlers of the sale in progress held back.</summary>
    private double _wgSaleCut;

    /// <summary>Who the console is pricing its pallets for, while it answers them.</summary>
    private EntityUid? _wgViewer;

    /// <summary>Prices the pallets for whoever asked. Their heat and company decide what they would be paid.</summary>
    private void WgQuoteFor(Entity<CargoPalletConsoleComponent> console, EntityUid viewer)
    {
        _wgViewer = viewer.IsValid() ? viewer : null;
        UpdatePalletConsoleInterface(console);
        _wgViewer = null;
    }

    /// <summary>Who the shown price is for: whoever asked, or else the first person looking at the console.</summary>
    private EntityUid? WgViewer(EntityUid console)
    {
        if (_wgViewer != null)
            return _wgViewer;

        foreach (var viewer in _uiSystem.GetActors(console, CargoPalletConsoleUiKey.Sale))
            return viewer;

        return null;
    }

    /// <summary>What the viewer's company would take of a payout, as the sale takes it.</summary>
    private int WgCompanyCut(EntityUid console, int payout)
    {
        return CompOrNull<ActorComponent>(WgViewer(console)) is { } actor
            ? EntityManager.System<WGCompanySystem>().CutFor(actor.PlayerSession, payout)
            : 0;
    }

    /// <summary>Notes the seller before a pallet sale, so its event can name them.</summary>
    private void WgBeginSale(EntityUid seller)
    {
        _wgSeller = seller.IsValid() ? seller : null;
        _wgSaleCut = 0;
    }

    /// <summary>Tells Wolfgate systems what a pallet sale held, and keeps what they hold back from its payout.</summary>
    private void WgRaisePalletSale(EntityUid console, HashSet<EntityUid> goods, EntityUid grid)
    {
        var ev = new WGPalletSaleEvent(goods, grid, console, _wgSeller, WgSaleModifier(console));
        RaiseLocalEvent(ref ev);
        _wgSaleCut = Math.Max(0, ev.Cut);
        _wgSeller = null;
    }

    /// <summary>What a sale's handlers would hold back from whoever the price is for.</summary>
    private double WgAppraisalCut(EntityUid console, HashSet<EntityUid> goods, EntityUid grid)
    {
        if (goods.Count == 0 || WgViewer(console) is not { } viewer)
            return 0;

        var ev = new WGPalletAppraisalEvent(WgWithContents(goods), grid, console, viewer, WgSaleModifier(console));
        RaiseLocalEvent(ref ev);
        return Math.Max(0, ev.Cut);
    }

    /// <summary>The market rate a console pays goods at, as <c>GetPalletGoods</c> applies it.</summary>
    private double WgSaleModifier(EntityUid console)
    {
        return TryComp<MarketModifierComponent>(console, out var modifier) && !modifier.Buy
            && _station.GetOwningStation(console) != null
            ? modifier.Mod
            : 1;
    }
}
