using System.Linq;
using Content.Shared._WG.Traders;

namespace Content.Server._WG.Traders;

/// <summary>Shops with shelves (<see cref="TraderShelfComponent"/>) that run out, fill up again and set the price.</summary>
public sealed partial class TraderShopSystem
{
    /// <summary>What one of an item costs with so many left of a full shelf.</summary>
    public static int ShelfPrice(int price, int left, int full, float scarce)
    {
        var missing = full <= 0 ? 0f : 1f - Math.Clamp((float) left / full, 0f, 1f);
        return Math.Max(price, (int) MathF.Ceiling(price * (1f + scarce * missing)));
    }

    /// <summary>Keeps a shop's shelves up to now, and gives what is on them at today's prices.</summary>
    private List<TraderStockEntry> Shelve(Entity<TraderShopComponent, TraderShelfComponent> ent, List<TraderStockEntry> entries)
    {
        var (_, shop, shelf) = ent;
        var now = _timing.CurTime;
        if (shop.Limited is not { } left)
        {
            shop.Limited = left = new Dictionary<string, int>();
            foreach (var entry in entries)
            {
                var full = Full(entry);
                left[entry.Item] = _random.Next(Math.Min(full, (int) MathF.Ceiling(full * shelf.StartLeast)), full + 1);
            }

            shelf.FilledAt = now;
        }

        var share = _fillAll ? 1f : shelf.FillHours <= 0 ? 0f : (float) ((now - shelf.FilledAt).TotalHours / shelf.FillHours);
        shelf.FilledAt = now;
        var shown = new List<TraderStockEntry>();
        foreach (var entry in entries)
        {
            var full = Full(entry);
            var coming = shelf.Coming.GetValueOrDefault(entry.Item) + full * share;
            var whole = (int) Math.Min(coming, full);
            var there = Math.Min(full, left.GetValueOrDefault(entry.Item) + whole);
            left[entry.Item] = there;
            shelf.Coming[entry.Item] = there == full ? 0f : coming - whole;
            if (there > 0)
                shown.Add(entry with { Price = ShelfPrice(entry.Price, there, full, shelf.Scarce) });
        }

        return shown;
    }

    /// <summary>Fills a shop's shelves up at once.</summary>
    public void FillShelves(Entity<TraderShopComponent> ent)
    {
        if (!HasComp<TraderShelfComponent>(ent))
            return;

        // Also where they never fill up by themselves.
        _fillAll = true;
        try
        {
            GetStock(ent);
        }
        finally
        {
            _fillAll = false;
        }
    }

    private bool _fillAll;

    /// <summary>A machine that never runs out of something still has a shelf only so long.</summary>
    private static int Full(TraderStockEntry entry) => entry.Amount < FiniteAmount ? (int) entry.Amount : TraderShopComponent.MaxPerLine;
}
