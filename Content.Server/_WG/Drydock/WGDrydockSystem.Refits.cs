using System.Linq;
using Content.Shared._WG.Drydock;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Ship refits at the drydock: selling a line's next tier, restoring owned tiers in repairs, and recording what a ship
/// owns once the work is done.
/// </summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>
    /// Adds the work that brings each owned refit back to tier: its share of every machine this repair rebuilds stock,
    /// then a refit item for each target below tier. Covered units cost the console's repair share.
    /// </summary>
    private void AddRefitRepairs(EntityUid ship, WGDrydockConsoleComponent comp, List<WGDrydockWorkItem> items)
    {
        var rebuilds = items.Where(i => i.Kind == WGDrydockWorkKind.Entity && i.Prototype != null).ToList();
        foreach (var (refit, owned) in _refits.Owned(ship))
        {
            if (!refit.Effect.Owned)
                continue;

            var survey = _refits.Survey(ship, refit, owned.Tier);
            var left = _refits.CoverageLeft(ship, refit, survey);

            foreach (var rebuild in rebuilds)
            {
                var lacking = _refits.Prospect(refit, rebuild.Prototype!.Value, owned.Tier);
                if (lacking.Sum() == 0)
                    continue;

                var materials = new Dictionary<string, int>();
                var full = new int[lacking.Length];
                var cost = _refits.Price(refit, owned.Tier, lacking, ref left, comp.RefitRepairShare, materials, full);
                rebuild.Cost += cost;
                rebuild.RefitCost += cost;
                rebuild.RefitMaterials ??= new Dictionary<string, int>();
                AddBill(rebuild.RefitMaterials, materials);
                rebuild.RefitUnits ??= new List<WGDrydockRefitUnits>();
                rebuild.RefitUnits.Add(new WGDrydockRefitUnits(refit.ID, owned.Tier, full));
            }

            foreach (var target in survey.Below)
            {
                items.Add(RefitItem(refit, owned.Tier, target, ref left, comp));
            }
        }
    }

    /// <summary>
    /// Lists the work to buy a refit line up to a tier, the next one when <paramref name="tier"/> is 0, or the reason it
    /// can't be sold.
    /// </summary>
    private string? BuildRefitWork(EntityUid ship, WGDrydockConsoleComponent comp, string refitId, int tier, out List<WGDrydockWorkItem> items)
    {
        items = new List<WGDrydockWorkItem>();
        if (!comp.Refits.Contains(refitId) ||!_prototype.TryIndex<WGShipRefitPrototype>(refitId, out var refit))
            return Loc.GetString("drydock-console-unknown-refit");

        var next = _refits.NextTier(ship, refit, out var survey);
        if (next == 0)
        {
            return survey != null && WGShipRefitSystem.Units(survey) == 0
                ? Loc.GetString("drydock-console-no-parts")
                : Loc.GetString("drydock-console-refit-maxed");
        }

        // Every tier from the next one up has work, since a unit short of a tier is short of those above it.
        if (tier != 0 && tier != next)
        {
            if (tier < next || tier > refit.Tiers.Count)
                return Loc.GetString("drydock-console-refit-tier-unavailable");

            survey = _refits.Survey(ship, refit, tier);
        }

        var owned = _refits.GetRefit(ship, refit.ID).Tier;
        var left = _refits.CoverageLeft(ship, refit, survey!);
        foreach (var target in survey!.Below)
        {
            items.Add(RefitItem(refit, owned, target, ref left, comp));
        }

        return null;
    }

    /// <summary>A refit item bringing one target up to its survey's tier, priced against the ship's coverage.</summary>
    private WGDrydockWorkItem RefitItem(WGShipRefitPrototype refit, int owned, WGRefitTarget target, ref int left, WGDrydockConsoleComponent comp)
    {
        var materials = new Dictionary<string, int>();
        var full = new int[target.Lacking.Length];
        var cost = _refits.Price(refit, owned, target.Lacking, ref left, comp.RefitRepairShare, materials, full);
        return new WGDrydockWorkItem
        {
            Kind = WGDrydockWorkKind.Upgrade,
            Target = target.Entity,
            Upgrade = refit.ID,
            Tier = target.Lacking.Length,
            Recorded = refit.Effect.Owned,
            Cost = cost,
            RefitCost = cost,
            RefitMaterials = materials,
            RefitUnits = new List<WGDrydockRefitUnits> { new(refit.ID, target.Lacking.Length, full) },
            LocalPos = target.LocalPos,
        };
    }

    /// <summary>
    /// One refit line for the console: the tier the ship owns, its units, and the price of each tier it can be bought to
    /// as a refit is charged before any price rule, with the parts the cranes would take for it.
    /// </summary>
    private WGDrydockUpgradeEntry BuildRefitEntry(EntityUid console, WGShipRefitPrototype refit, EntityUid? ship, WGDrydockConsoleComponent comp,
        WGDrydockMaterialPaymentComponent? pay, List<EntityUid> cranes, bool scan)
    {
        var entry = new WGDrydockUpgradeEntry
        {
            Id = refit.ID,
            Name = Loc.GetString(refit.Name),
            Mark = refit.Mark is { } mark ? Loc.GetString(mark) : null,
            Lamp = refit.Lamp is { } lamp ? Loc.GetString(lamp) : null,
            MaxTier = refit.Tiers.Count,
        };

        if (ship is not { } shipUid)
            return entry;

        var owned = _refits.GetRefit(shipUid, refit.ID).Tier;
        entry.Tier = owned;

        // Skipped during a job, when the refit keys are disabled.
        if (!scan || refit.Tiers.Count == 0)
            return entry;

        entry.NextTier = _refits.NextTier(shipUid, refit, out var survey);
        survey ??= _refits.Survey(shipUid, refit, Math.Max(1, owned));
        entry.Units = WGShipRefitSystem.Units(survey);
        if (entry.NextTier == 0)
        {
            // Nothing owns a plating line, so its lamp lights once no wall is left to replace.
            if (!refit.Effect.Owned && entry.Units > 0)
                entry.Tier = entry.MaxTier;
            return entry;
        }

        for (var tier = entry.NextTier; tier <= refit.Tiers.Count; tier++)
        {
            var at = tier == entry.NextTier ? survey : _refits.Survey(shipUid, refit, tier);
            entry.Steps.Add(RefitStep(console, shipUid, refit, owned, at, comp, pay, cranes));
        }

        var next = entry.Steps[0];
        entry.NextPrice = next.Price;
        entry.NextMaterials = next.Materials;
        entry.NextParts = next.Parts;
        return entry;
    }

    /// <summary>What buying a refit line up to a survey's tier costs, in credits and, on a material console, in materials and parts.</summary>
    private WGDrydockRefitStep RefitStep(EntityUid console, EntityUid ship, WGShipRefitPrototype refit, int owned, WGRefitSurvey survey,
        WGDrydockConsoleComponent comp, WGDrydockMaterialPaymentComponent? pay, List<EntityUid> cranes)
    {
        var left = _refits.CoverageLeft(ship, refit, survey);
        var items = new List<WGDrydockWorkItem>();
        foreach (var target in survey.Below)
        {
            items.Add(RefitItem(refit, owned, target, ref left, comp));
        }

        var step = new WGDrydockRefitStep
        {
            Tier = survey.Tier,
            Price = WorkPrice(console, ship, comp, refit.ID, items),
        };

        if (pay != null)
        {
            foreach (var item in items)
            {
                item.Materials = RefitBill(pay, item);
            }

            AssignParts(cranes, items);
            step.Materials = SumBills(items);
            step.Parts = SumParts(items);
        }

        if (refit.Effect is WGHullPlatingRefit)
            AddSides(step, refit.ID, console, ship, comp, items);

        return step;
    }

    /// <summary>
    /// Records the refit lines a job brought up. A job that finished buys its tier, or with items skipped the highest tier
    /// every unit still reaches; the coverage then counts the units that reach it. Any job widens the coverage to the units
    /// now at the owned tier.
    /// </summary>
    private void RecordRefits(WGDrydockJobComponent job, JobEnd end)
    {
        if (TerminatingOrDeleted(job.Ship))
            return;

        foreach (var (refitId, tier) in job.Refits)
        {
            if (!_prototype.TryIndex<WGShipRefitPrototype>(refitId, out var refit))
                continue;

            var (owned, coverage) = _refits.GetRefit(job.Ship, refitId);
            var newTier = end == JobEnd.Finished ? Math.Max(tier, owned) : owned;
            while (job.Skipped > 0 && newTier > owned && _refits.Survey(job.Ship, refit, newTier).Below.Count > 0)
            {
                newTier--;
            }

            var bought = newTier > owned;
            if (newTier == 0)
                continue;

            var reaching = _refits.Survey(job.Ship, refit, newTier).UnitsAtTier;
            _refits.SetRefit(job.Ship, refitId, newTier, bought ? reaching : Math.Max(coverage, reaching));
        }
    }
}
