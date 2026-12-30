using Content.Server._WG.Underground;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Contracts;
using Content.Shared.Store.Components;

namespace Content.Server._WG.Contracts;

/// <summary>Rook's stock and repeat limits for private work.</summary>
public sealed partial class WGContractSystem
{
    private static readonly TimeSpan RepeatDelay = TimeSpan.FromMinutes(20);

    /// <summary>How often the night window's rare stock changes.</summary>
    private static readonly TimeSpan StockPeriod = TimeSpan.FromMinutes(30);

    private readonly Dictionary<(WGContractHolder, string), TimeSpan> _repeats = new();
    private readonly Dictionary<WGContractHolder, TimeSpan> _privateOffers = new();

    /// <summary>Private offers and the first restricted stock open with tier three.</summary>
    private int PrivateOfferStanding => Rank(RankForTier(3)).From;

    /// <summary>Rook sells the travelling case with the second band of stock.</summary>
    private int CaseStanding => Rank(RankForTier(4)).From;

    /// <summary>Rook uses the shared thresholds and a local name for each non-negative rank.</summary>
    private string RankLabel(string client, int index)
    {
        var rank = Rank(index);
        if (client != Fixer || rank.From < 0)
            return Loc.GetString(rank.Name);

        if (rank.FirstLook && index > FirstLookRank())
            return Loc.GetString("wg-hollow-partner");
        return Loc.GetString(rank.FirstLook ? "wg-hollow-inner" : rank.Tier switch
        {
            5 => "wg-hollow-operator",
            4 => "wg-hollow-trusted",
            3 => "wg-hollow-associate",
            _ => "wg-hollow-outsider",
        });
    }

    private void OnRookHullRequest(Entity<ShipyardConsoleComponent> ent, ref WGRookHullRequest args)
    {
        if (args.UiKey is not ShipyardConsoleUiKey.Syndicate || !_ui.IsUiOpen(ent.Owner, args.UiKey, args.Actor))
            return;

        if (HolderOf(args.Actor) is { } holder && !_loaded.Contains(holder))
            EnsureLoaded(holder);

        SendHullProgress(ent.Owner, args.Actor);
    }

    /// <summary>Refresh an open shipyard after loading standing or earning a new rank.</summary>
    private void RefreshHullProgress(WGContractHolder holder)
    {
        if (MobOf(holder) is not { } buyer)
            return;

        foreach (var (console, key) in _ui.GetActorUis(buyer))
        {
            if (key is ShipyardConsoleUiKey.Syndicate)
                SendHullProgress(console, buyer);
        }
    }

    private void SendHullProgress(EntityUid console, EntityUid buyer)
    {
        var state = new WGRookHullState();
        var holder = HolderOf(buyer);
        var loading = holder is { } who && !_loaded.Contains(who);
        var points = holder is { } user ? Standing(user, Fixer) : 0;
        foreach (var (vessel, needed) in _proto.Index<WGContractorPrototype>(Fixer).Hulls)
        {
            state.Progress[vessel] = loading
                ? Loc.GetString("wg-contract-record-loading")
                : Loc.GetString("wg-hollow-hull-progress", ("rank", RankLabel(Fixer, RankOf(needed))),
                    ("current", points), ("needed", needed));
            if (loading || holder == null || points < needed)
                state.Locked.Add(vessel);
        }

        _ui.ServerSendUiMessage(console, ShipyardConsoleUiKey.Syndicate, state, buyer);
    }

    /// <summary>Everyone who was on a job must wait before going on the same one again, whoever signs.</summary>
    private string? RepeatRestriction(WGContractHolder who, WGContractPrototype template)
    {
        var remaining = _repeats.GetValueOrDefault((who, template.ID)) - _timing.CurTime;
        return remaining > TimeSpan.Zero
            ? Loc.GetString("wg-hollow-repeat", ("minutes", (int) Math.Ceiling(remaining.TotalMinutes)))
            : null;
    }

    /// <summary>Gate only this machine's cloned listings, preserving the original prices and conditions.</summary>
    private void OnVendorInit(Entity<WGHollowVendorComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<StoreComponent>(ent, out var store))
            return;

        foreach (var listing in store.FullListingsCatalog)
        {
            if (!listing.Categories.Overlaps(store.Categories)
                || !listing.OriginalCost.TryGetValue("Telecrystal", out var price) || price < 15)
                continue;

            var points = price.Int() switch
            {
                >= 70 => Rank(FirstLookRank()).From,
                >= 40 => Rank(RankForTier(5)).From,
                >= 25 => CaseStanding,
                _ => PrivateOfferStanding,
            };
            listing.Conditions ??= new();
            listing.Conditions.Add(new WGHollowStandingCondition { Points = points, Rotates = price >= 25 });
        }
    }

    /// <summary>Rotate one third of the rare stock out every half hour, consistently for all customers.</summary>
    public static bool InStock(string id, TimeSpan time)
    {
        var group = 0;
        foreach (var ch in id)
            group = (group * 31 + ch) % 3;

        return group != (int) (time.Ticks / StockPeriod.Ticks) % 3;
    }

    /// <summary>Check again on purchase even when a store was left open.</summary>
    public bool InStock(string id) => InStock(id, _timing.CurTime);

    /// <summary>How long until everything out of stock now comes back, as another third goes out.</summary>
    public TimeSpan UntilRestock() => TimeSpan.FromTicks(StockPeriod.Ticks - _timing.CurTime.Ticks % StockPeriod.Ticks);

    /// <summary>Availability of the night window's restricted stock, checked again at purchase.</summary>
    public bool RookCustomer(EntityUid mob, int required) =>
        IsIndependent(mob) && HolderOf(mob) is { } who && Standing(who, Fixer) >= required;
}
