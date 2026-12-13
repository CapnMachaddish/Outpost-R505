using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.TradeGoods.Systems;

/// <summary>
/// The per-buyer cap on capped goods (luxuries): one player takes at most so many crates of a good from one station's
/// vendors, single vends and bulk orders alike, in a rolling window.
/// </summary>
public sealed partial class WGTradeMarketSystem
{
    /// <summary>When each player took each crate of a capped good from each station, oldest first.</summary>
    private readonly Dictionary<(NetUserId User, EntityUid Grid, string Good), List<TimeSpan>> _buys = new();

    /// <summary>Crates of a good a buyer may still take from a station's vendors now; int.MaxValue for a good with no cap.</summary>
    public int BuyerAllowance(EntityUid buyer, EntityUid grid, string good)
    {
        var profile = Profile(grid);
        if (!Capped(profile, good) || !TryComp<ActorComponent>(buyer, out var actor))
            return int.MaxValue;

        if (!_buys.TryGetValue((actor.PlayerSession.UserId, grid, good), out var times))
            return profile.BuyerCap;

        var since = _timing.CurTime - profile.BuyerCapWindow;
        times.RemoveAll(time => time <= since);
        return Math.Max(0, profile.BuyerCap - times.Count);
    }

    /// <summary>Notes crates of a capped good a buyer took from a station.</summary>
    public void RecordBuy(EntityUid buyer, EntityUid grid, string good, int quantity)
    {
        if (quantity <= 0 || !Capped(Profile(grid), good) || !TryComp<ActorComponent>(buyer, out var actor))
            return;

        var key = (actor.PlayerSession.UserId, grid, good);
        if (!_buys.TryGetValue(key, out var times))
            _buys[key] = times = new List<TimeSpan>();

        for (var i = 0; i < quantity; i++)
        {
            times.Add(_timing.CurTime);
        }
    }

    /// <summary>
    /// Whether a vend of a capped good would take a buyer past the cap, telling them so at the vendor. Grid-less vendors
    /// and goods with no cap are never refused.
    /// </summary>
    public bool BuyerCapRefuses(EntityUid vendor, EntityUid buyer, string good, int quantity = 1)
    {
        if (Transform(vendor).GridUid is not { } grid || BuyerAllowance(buyer, grid, good) >= quantity)
            return false;

        var profile = Profile(grid);
        _popup.PopupEntity(Loc.GetString("wg-trade-buyer-cap", ("count", profile.BuyerCap),
            ("minutes", (int) profile.BuyerCapWindow.TotalMinutes)), vendor, buyer);
        return true;
    }

    private bool Capped(Content.Shared._WG.TradeGoods.WGTradeMarketPrototype profile, string good)
    {
        if (profile.BuyerCap <= 0 || profile.BuyerCapGroup.Length == 0)
            return false;

        foreach (var member in Group(profile, profile.BuyerCapGroup))
        {
            if (member.Id == good)
                return true;
        }

        return false;
    }
}
