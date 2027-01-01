using System.Linq;
using Content.Server._WG.ShipAccess;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Companies;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Access.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.StationRecords;
using Robust.Shared.Player;

namespace Content.Server._WG.Companies;

public sealed partial class WGCompanySystem
{
    [Dependency] private WGShipAccessServerSystem _shipAccess = default!;
    [Dependency] private WGShipAccessSystem _shipKeys = default!;
    [Dependency] private SharedShuttleSystem _shuttles = default!;

    /// <summary>The ID card key each member spawned with this round, for Company ship access.</summary>
    private readonly Dictionary<int, WGShipAccessKey> _memberKeys = new();
    private TimeSpan _nextAccessSync;

    private void InitializeAccess()
    {
        SubscribeLocalEvent<WGShipAccessComponent, WGShipCompanyLinkEvent>(OnLinkCompany);
        SubscribeLocalEvent<WGCompanyShipComponent, ComponentShutdown>(OnCompanyShipRemoved);
    }

    /// <summary>Remembers the key of a member's issued ID card.</summary>
    private void CaptureMemberKey(int profile, EntityUid card)
    {
        if (_shipKeys.TryGetKey(card, out var key))
            _memberKeys[profile] = key;
    }

    /// <summary>Copies the rank on a member's ID into their station record, for screens that show its job icon and title.</summary>
    private void SyncRecordRank(EntityUid card)
    {
        if (!TryComp<StationRecordKeyStorageComponent>(card, out var storage) || storage.Key is not { } key ||
            TerminatingOrDeleted(key.OriginStation) || !_records.TryGetRecord<GeneralStationRecord>(key, out var record))
            return;
        var rank = CompOrNull<WGCompanyRankIconComponent>(card)?.RankId ?? 0;
        // A card retitled since spawning, by an ID console or a crew role, keeps that title.
        var title = CompOrNull<WGCompanyIdComponent>(card)?.Title;
        var retitled = !string.IsNullOrEmpty(title) && CompOrNull<IdCardComponent>(card)?.LocalizedJobTitle == title && record.JobTitle != title;
        if (record.WGCompanyRank == rank && !retitled)
            return;
        record.WGCompanyRank = rank;
        if (retitled)
            record.JobTitle = title!;
        _records.Synchronize(key);
    }

    /// <summary>Links a ship to the company of the player setting Company access.</summary>
    private void OnLinkCompany(Entity<WGShipAccessComponent> ship, ref WGShipCompanyLinkEvent args)
    {
        if (!_players.TryGetSessionByEntity(args.Actor, out var session) || !IsPlayingVagrant(session) || CompanyIdOf(session) is not { } id ||
            !_companies.TryGetValue(id, out var company))
            return;
        _shipAccess.SetCompany(ship, id, company.Name, CompanyKeys(company));
    }

    private IEnumerable<WGShipAccessKey> CompanyKeys(Company company) =>
        company.Members.Keys.Where(_memberKeys.ContainsKey).Select(profile => _memberKeys[profile]);

    /// <summary>Keeps linked ships' member keys current, links company ships, and paints company ships' IFF.</summary>
    private void SyncCompanyAccess()
    {
        if (_timing.CurTime < _nextAccessSync)
            return;
        _nextAccessSync = _timing.CurTime + TimeSpan.FromSeconds(2);
        // ID record keys are issued after spawning finishes, so pick them up from members' worn cards here.
        foreach (var session in _players.Sessions)
        {
            if (MemberBody(session) is not { } found || !_shipKeys.TryGetWornCard(found.Body, out var card) ||
                !_spawnedSlots.TryGetValue(session.UserId, out var slot) || !_profileIds.TryGetValue(session.UserId, out var ids) ||
                !ids.TryGetValue(slot, out var profile))
                continue;
            CaptureMemberKey(profile, card);
            SyncRecordRank(card);
        }
        var ships = EntityQueryEnumerator<WGShipAccessComponent>();
        while (ships.MoveNext(out var uid, out var access))
        {
            var id = access.CompanyId ?? CompOrNull<WGCompanyShipComponent>(uid)?.CompanyId;
            if (id == null)
                continue;
            if (_companies.TryGetValue(id.Value, out var company))
                _shipAccess.SetCompany((uid, access), company.Id, company.Name, CompanyKeys(company));
            else
                _shipAccess.SetCompany((uid, access), null, null, Array.Empty<WGShipAccessKey>());
        }
        var disbanded = new List<EntityUid>();
        var flown = EntityQueryEnumerator<WGCompanyShipComponent, IFFComponent>();
        while (flown.MoveNext(out var uid, out var ship, out var iff))
        {
            if (!_companies.TryGetValue(ship.CompanyId, out var company))
            {
                disbanded.Add(uid);
                continue;
            }
            if (ship.Name != company.Name || ship.Tag != company.Tag || ship.Colour != company.Colour)
            {
                ship.Name = company.Name;
                ship.Tag = company.Tag;
                ship.Colour = company.Colour;
                Dirty(uid, ship);
            }
            // A faction hull shows only its faction; the company's colour is for factionless ships.
            TryComp<CompanyComponent>(uid, out var faction);
            if (WGCompanyFamily.Of(faction?.CompanyName.Id).Length > 0)
            {
                if (ship.PreviousIffColour is { } own)
                {
                    ship.PreviousIffColour = null;
                    _shuttles.SetIFFColor(uid, own, iff);
                }
                continue;
            }
            // A "None" faction's white would otherwise replace the company's colour on radar labels.
            if (faction != null && !string.IsNullOrEmpty(faction.CompanyName))
            {
                faction.CompanyName = string.Empty;
                Dirty(uid, faction);
            }
            var radar = WGCompanyPolicy.RadarColour(ship.Colour);
            if (iff.Color == radar)
                continue;
            ship.PreviousIffColour ??= iff.Color;
            _shuttles.SetIFFColor(uid, radar, iff);
        }
        foreach (var uid in disbanded)
            RemComp<WGCompanyShipComponent>(uid);
    }

    /// <summary>Flies a ship bought with a member's ID under their company.</summary>
    public void MarkBoughtShip(EntityUid ship, EntityUid card)
    {
        if (!TryComp<WGCompanyIdComponent>(card, out var marker) || !_companies.TryGetValue(marker.CompanyId, out var company))
            return;
        var flown = EnsureComp<WGCompanyShipComponent>(ship);
        flown.CompanyId = company.Id;
        flown.Name = company.Name;
        flown.Tag = company.Tag;
        flown.Colour = company.Colour;
        Dirty(ship, flown);
    }

    /// <summary>
    /// Flies a ship for a company, or for none, as staff set it: the radar colour and Company access follow.
    /// False when the company doesn't exist.
    /// </summary>
    public bool SetShipCompany(EntityUid ship, int? companyId)
    {
        TryComp<WGShipAccessComponent>(ship, out var access);
        if (companyId is not { } id)
        {
            RemComp<WGCompanyShipComponent>(ship);
            if (access != null)
                _shipAccess.SetCompany((ship, access), null, null, Array.Empty<WGShipAccessKey>());
            return true;
        }

        if (!_companies.TryGetValue(id, out var company))
            return false;
        var flown = EnsureComp<WGCompanyShipComponent>(ship);
        flown.CompanyId = company.Id;
        flown.Name = company.Name;
        flown.Tag = company.Tag;
        flown.Colour = company.Colour;
        Dirty(ship, flown);
        if (access != null)
            _shipAccess.SetCompany((ship, access), company.Id, company.Name, CompanyKeys(company));
        return true;
    }

    /// <summary>A ship that stops flying for a company gets its own IFF colour back.</summary>
    private void OnCompanyShipRemoved(Entity<WGCompanyShipComponent> ship, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ship))
            return;
        if (ship.Comp.PreviousIffColour is { } colour)
            _shuttles.SetIFFColor(ship, colour);
    }
}
