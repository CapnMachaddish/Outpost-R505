using System.Linq;
using Content.Shared._WG.Drydock;

namespace Content.Server._WG.Drydock;

/// <summary>
/// What Anvilhold would charge, in credits, for the work a mobile drydock offers in materials (#1291): the same repair
/// and refits priced with an Anvilhold berth console's own settings and the yard's live service price.
/// </summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>How long a ship's Anvilhold quote is reused before it is worked out again.</summary>
    private static readonly TimeSpan AnvilholdQuoteLife = TimeSpan.FromSeconds(10);

    private readonly Dictionary<EntityUid, (TimeSpan At, int Work, int Repair, Dictionary<string, int> Refits)> _anvilholdQuotes = new();
    private EntityUid? _anvilholdConsole;

    /// <summary>
    /// Anvilhold's credit price for repairing the ship and for each tier a refit can be bought to, by
    /// <see cref="WGDrydockQuote.RefitKey"/>; zero where there is none. A quote
    /// is reused for a few seconds while the work it was for, given as <paramref name="work"/>, stays the same.
    /// </summary>
    private (int Repair, Dictionary<string, int> Refits) AnvilholdQuote(EntityUid ship, int work)
    {
        if (_anvilholdQuotes.TryGetValue(ship, out var cached) && cached.Work == work
            && _timing.CurTime - cached.At < AnvilholdQuoteLife)
            return (cached.Repair, cached.Refits);

        var repair = 0;
        var refits = new Dictionary<string, int>();
        if (AnvilholdConsole() is { } anvil)
        {
            var items = BuildRepairItems(ship, anvil.Comp);
            if (items.Count > 0)
                repair = WorkPrice(anvil.Owner, ship, anvil.Comp, null, items);

            foreach (var refit in anvil.Comp.Refits)
            {
                if (BuildWork(ship, anvil.Comp, refit, out var refitWork) != null || refitWork.Count == 0
                    || !_prototype.TryIndex<WGShipRefitPrototype>(refit, out var proto))
                    continue;

                var next = refitWork.Max(i => i.Tier);
                refits[WGDrydockQuote.RefitKey(refit, next)] = WorkPrice(anvil.Owner, ship, anvil.Comp, refit, refitWork);
                for (var tier = next + 1; tier <= proto.Tiers.Count; tier++)
                {
                    if (BuildWork(ship, anvil.Comp, refit, out var tierWork, tier) == null)
                        refits[WGDrydockQuote.RefitKey(refit, tier)] = WorkPrice(anvil.Owner, ship, anvil.Comp, refit, tierWork);
                }
            }
        }

        // Ships come and go; drop old quotes now and then so the cache stays small.
        if (_anvilholdQuotes.Count > 64)
        {
            foreach (var stale in _anvilholdQuotes.Where(q => _timing.CurTime - q.Value.At >= AnvilholdQuoteLife).Select(q => q.Key).ToList())
            {
                _anvilholdQuotes.Remove(stale);
            }
        }

        _anvilholdQuotes[ship] = (_timing.CurTime, work, repair, refits);
        return (repair, refits);
    }

    /// <summary>A fingerprint of a repair's work, so a quote is worked out again as soon as the damage changes.</summary>
    private static int WorkSignature(List<WGDrydockWorkItem> items)
    {
        var hash = new HashCode();
        hash.Add(items.Count);
        foreach (var item in items)
        {
            hash.Add(item.Cost);
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// A berth console at Anvilhold: one that charges credits, isn't a chop shop's, and stands on the drydock station,
    /// which is the unbreakable grid.
    /// </summary>
    private Entity<WGDrydockConsoleComponent>? AnvilholdConsole()
    {
        if (_anvilholdConsole is { } known && !TerminatingOrDeleted(known) && TryComp<WGDrydockConsoleComponent>(known, out var knownComp))
            return (known, knownComp);

        _anvilholdConsole = null;
        var query = EntityQueryEnumerator<WGDrydockConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (HasComp<WGDrydockMaterialPaymentComponent>(uid)
                || HasComp<WGDrydockChopShopComponent>(uid)
                || xform.GridUid is not { } grid
                || !HasComp<WGDrydockUnbreakableComponent>(grid))
                continue;

            _anvilholdConsole = uid;
            return (uid, comp);
        }

        return null;
    }
}
