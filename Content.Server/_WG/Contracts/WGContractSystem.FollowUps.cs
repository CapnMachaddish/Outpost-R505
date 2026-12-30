using System.Linq;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Contracts;

namespace Content.Server._WG.Contracts;

/// <summary>Work posted for a crew on a site it has just finished with, such as a planet expedition's cleared site.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>The world a ground map is the surface of, or null for a map that is no world's ground.</summary>
    public string? GroundWorld(EntityUid ground)
    {
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.GroundMap == ground)
                return network.Surface;
        }

        return null;
    }

    /// <summary>
    /// Posts an offer on a site of a world's ground, held for it and reserved for a holder's crew: a planetside survey,
    /// recovery or construction the crew could take on that world. Null if none fits or the site isn't free.
    /// </summary>
    public WGContract? PostSiteOffer(WGContractHolder holder, EntityUid ground, int index)
    {
        if (GroundWorld(ground) is not { } world || ExcludedWorlds.Contains(world)
            || !TryComp<WGPlanetPoiComponent>(ground, out var record) || index < 0 || index >= record.Sites.Count
            || record.Sites[index] is not { ExpeditionClaim: null, ContractClaim: null, City: false }
            || BoardStation() is not { } board)
            return null;

        var homes = ContractorHomes();
        var templates = SiteOfferTemplates(holder, world, homes);
        var now = _timing.CurTime;
        for (var attempt = 0; attempt < 4 && templates.Count > 0; attempt++)
        {
            var template = PickWeighted(templates);
            templates.Remove(template);

            // A roll that couldn't keep the site went to another one, which is not this site's work.
            if (Build(template, homes, board, now, (ground, world, index)) is not { } offer
                || offer.PlanetGround != ground || offer.PreferredSite != index)
                continue;

            HoldSite(offer, ground, world, index);
            offer.ReservedFor = holder.User;
            offer.Deadline = now + FollowUpLifetime;
            _contracts[offer.Id] = offer;
            _dirty = true;
            Tell(holder, Loc.GetString("wg-contract-follow-up", ("title", Title(offer)), ("minutes", (int) FollowUpLifetime.TotalMinutes)));
            return offer;
        }

        Log.Debug($"No site offer fits {holder.Character} ({holder.User}) on {world}.");
        return null;
    }

    /// <summary>Planetside surveys, recoveries and constructions the board posts on a world that a holder's crew may take.</summary>
    private List<WGContractPrototype> SiteOfferTemplates(WGContractHolder holder, string world, Dictionary<string, EntityUid> homes)
    {
        var players = _players.PlayerCount;
        var crew = CrewSize(holder.User);
        var company = MobOf(holder) is { } mob ? CompOrNull<CompanyComponent>(mob)?.CompanyName.Id : null;
        return _proto.EnumeratePrototypes<WGContractPrototype>()
            .Where(t => t.Objective is WGContractSurvey or WGContractRecovery or WGContractConstruct
                        && t.Objective.Planet is { Cavern: false } planet && WorldAllowed(planet, world)
                        // Weight 0 marks a chain link, posted only after the link before it.
                        && t.Weight > 0 && t.MinPlayers <= players && t.MinCrew <= crew && PresetAllows(t)
                        && homes.ContainsKey(t.Contractor))
            .Where(t =>
            {
                var contractor = _proto.Index(t.Contractor);
                var rank = RankOf(Standing(holder, t.Contractor));
                return (contractor.Companies.Count == 0 || company != null && contractor.Companies.Any(c => c.Id == company))
                       && Rank(rank).Tier > 0 && rank >= RankForTier(t.Tier);
            })
            .ToList();
    }
}
