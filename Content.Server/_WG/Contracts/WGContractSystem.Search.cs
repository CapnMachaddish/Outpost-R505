using System.Linq;
using System.Numerics;
using Content.Shared._WG.Contracts;
using Content.Shared.Mobs.Components;

namespace Content.Server._WG.Contracts;

/// <summary>
/// Help finding what is left at a site: once one den, find or anomaly of several is left, or the crew has searched for ten
/// minutes, the contract says which way the nearest lies.
/// </summary>
public sealed partial class WGContractSystem
{
    /// <summary>How long a crew searches a site before it is told where to look.</summary>
    public static readonly TimeSpan SearchTime = TimeSpan.FromMinutes(10);

    private sealed record SiteSearch(List<EntityUid> Left, int Count);

    /// <summary>What is still to be found at a contract's site, and how many there were; null for work with nothing to search for.</summary>
    private SiteSearch? Search(WGContract contract)
    {
        return Objective(contract) switch
        {
            WGContractClear => new SiteSearch(contract.Targets.Where(target => !Cleared(target)).ToList(), contract.Targets.Count),
            WGContractRecovery => new SiteSearch(contract.Items.Where(item => Unfound(contract, item)).ToList(), contract.Items.Count),
            WGContractSurvey => new SiteSearch(contract.Anomalies.Where(anomaly => !TerminatingOrDeleted(anomaly) && !contract.Scanned.Contains(anomaly)).ToList(),
                contract.Anomalies.Count),
            _ => null,
        };
    }

    /// <summary>Whether an item to recover still lies at the site and nobody is carrying it.</summary>
    private bool Unfound(WGContract contract, EntityUid item)
    {
        if (TerminatingOrDeleted(item) || CompOrNull<WGContractItemComponent>(item)?.Delivered == true || OffSite(contract, item))
            return false;

        for (var parent = Transform(item).ParentUid; parent.IsValid(); parent = Transform(parent).ParentUid)
        {
            if (HasComp<MobStateComponent>(parent))
                return false;
        }

        return true;
    }

    /// <summary>Counts the time a crew has been at the site of a contract with something to find.</summary>
    private void UpdateSearch(WGContract contract)
    {
        if (contract.Searched < SearchTime && Objective(contract) is WGContractClear or WGContractRecovery or WGContractSurvey
            && CrewBodies(contract).Any(body => !OffSite(contract, body)))
            contract.Searched += CheckInterval;
    }

    /// <summary>Which way the nearest thing left to find lies from a viewer, once the crew is due the help.</summary>
    private string? SearchBearing(WGContract contract, EntityUid viewer)
    {
        if (Search(contract) is not { Left.Count: > 0 } search
            || contract.Searched < SearchTime && (search.Left.Count > 1 || search.Count < 2))
            return null;

        var at = _transform.GetMapCoordinates(viewer);
        var nearest = search.Left
            .Select(target => _transform.GetMapCoordinates(target))
            .Where(spot => spot.MapId == at.MapId)
            .OrderBy(spot => Vector2.DistanceSquared(spot.Position, at.Position))
            .FirstOrDefault();
        return nearest.MapId == at.MapId && BearingFrom(viewer, nearest) is { } bearing
            ? Loc.GetString("wg-contract-bearing-search", ("left", search.Left.Count), ("bearing", bearing))
            : null;
    }
}
