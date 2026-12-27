using Content.Server._WG.TradeGoods.Components;
using Content.Server.Access.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Access.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Ghost;

// The faction of somebody who has none of their own, such as a cyborg that was built and not spawned into a job.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private WGBorgIdCardSystem _borgCards = default!;
    [Dependency] private WGShipAccessSystem _shipAccess = default!;

    /// <summary>
    /// Fills in a person's faction: their own, which no card changes, else the one on the ID card they wear, else for an AI the
    /// one of the ship or station its core is on.
    /// </summary>
    private void SetPersonFaction(ref GhostOrbitTarget target, EntityUid uid, bool isAdmin)
    {
        SetFaction(ref target, uid);
        if (target.Faction == null)
            SetCompany(ref target, CardCompany(uid) ?? (_stationAi.WGAiIn(uid) is { } ai ? HomeCompany(ai, isAdmin) : null));
    }

    /// <summary>
    /// The company on the ID card in somebody's ID slot, or on one a cyborg carries, which has no such slot. A card in anybody
    /// else's hand says nothing about them.
    /// </summary>
    private string? CardCompany(EntityUid uid)
    {
        if (_shipAccess.TryGetWornCard(uid, out var worn) && CompanyOn(worn) is { } company)
            return company;
        if (!HasComp<BorgChassisComponent>(uid))
            return null;

        foreach (var (_, held) in _shipAccess.HeldCards(uid))
        {
            if (CompanyOn(held) is { } carried)
                return carried;
        }

        foreach (var item in _borgCards.StowedItems(uid))
        {
            if (_idCards.TryGetIdCard(item, out var card) && CompanyOn(card) is { } stowed)
                return stowed;
        }

        return null;
    }

    /// <summary>The company a card names, or that of the job it was printed for: a spare card has only that.</summary>
    private string? CompanyOn(EntityUid card)
    {
        if (CompOrNull<IdCardComponent>(card)?.CompanyName.Id is { } named && WGCompanyFamily.Of(named).Length > 0)
            return named;

        return CompOrNull<PresetIdCardComponent>(card)?.JobName is { } id && _proto.TryIndex(id, out var job)
            && WGCompanyFamily.Of(job.AssignedCompany.Id).Length > 0
                ? job.AssignedCompany.Id
                : null;
    }

    /// <summary>The company of an AI, or of the ship or station that its core is on.</summary>
    private string? HomeCompany(EntityUid ai, bool isAdmin)
    {
        if (TerminatingOrDeleted(ai))
            return null;
        if (CompOrNull<CompanyComponent>(ai)?.CompanyName.Id is { } own && WGCompanyFamily.Of(own).Length > 0)
            return own;
        if (Transform(ai).GridUid is not { } grid || HasComp<MapComponent>(grid) || !isAdmin && HullHidden(grid))
            return null;

        return IsShip(grid) ? CompOrNull<CompanyComponent>(grid)?.CompanyName.Id : PlaceCompany(grid, CompOrNull<WGTradeStationComponent>(grid)?.Id);
    }
}
