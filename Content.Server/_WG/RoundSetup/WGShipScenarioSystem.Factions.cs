using System.Linq;
using Content.Server._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.RoundSetup;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RoundSetup;

public sealed partial class WGShipScenarioSystem
{
    [Dependency] private IComponentFactory _factionComponents = default!;

    /// <summary>The shipyard console the ASF sells its ships from.</summary>
    private static readonly EntProtoId AsfShipyard = "WGAsfComputerShipyard";

    /// <summary>
    /// TSF and PDV offer the ships on their existing T0 and T1 vouchers, including downstream additions. VG and USSP
    /// have no tier vouchers: they offer their shipyard's purchasable ships and every ship on one of their
    /// company's vouchers, which a TSF or PDV crew would also buy with cash. A voucher-only ship on no voucher stays out.
    /// MMC and ASF offer what their shipyards sell; their voucher ships are earned by research.
    /// Empty for contractors and Caelestinus, whose ships go by the job (<see cref="IsFactionVessel"/>).
    /// </summary>
    private HashSet<string> FactionVessels(WGCrewFaction faction)
    {
        var vessels = new HashSet<string>();
        var company = WGFactionCrewPolicy.Company(faction);
        var prefix = faction switch { WGCrewFaction.TSF => "Tsf", WGCrewFaction.PDV => "Pdv", _ => null };
        if (prefix != null)
        {
            foreach (var tier in new[] { 0, 1 })
            {
                if (_prototypes.TryIndex<EntityPrototype>($"ShipVoucher{prefix}T{tier}", out var prototype))
                    AddVoucher(prototype, company, vessels);
            }
            return vessels;
        }
        if (company == null || FactionGroup(faction) is not { } group)
            return vessels;
        if (faction is WGCrewFaction.VG or WGCrewFaction.USSP && VoucherVessels().TryGetValue(company, out var vouchered))
            vessels.UnionWith(vouchered);
        // The Federation's hulls are in the group for ships no yard sells, so its own yard says which are its.
        if (faction == WGCrewFaction.ASF)
        {
            if (_prototypes.Index(AsfShipyard).Components.TryGetComponent<ShipyardListingComponent>(_factionComponents, out var yard))
            {
                vessels.UnionWith(yard.Shuttles.Where(id =>
                    _prototypes.TryIndex<VesselPrototype>(id, out var listed) && listed.Purchasable));
            }
            return vessels;
        }
        foreach (var vessel in _prototypes.EnumeratePrototypes<VesselPrototype>())
        {
            if (vessel.Group == group && vessel.Purchasable)
                vessels.Add(vessel.ID);
        }
        return vessels;
    }

    /// <summary>Every voucher's ships by company, built once per prototype load.</summary>
    private Dictionary<string, HashSet<string>> VoucherVessels()
    {
        if (_voucherVessels != null)
            return _voucherVessels;
        _voucherVessels = new Dictionary<string, HashSet<string>>();
        foreach (var prototype in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (!prototype.Components.TryGetComponent<ShipyardVoucherComponent>(_factionComponents, out var voucher) ||
                voucher.CompanyName is not { } company)
                continue;
            if (!_voucherVessels.TryGetValue(company, out var set))
                _voucherVessels[company] = set = new HashSet<string>();
            foreach (var id in voucher.Vessels)
                set.Add(id.Id);
        }
        return _voucherVessels;
    }

    private Dictionary<string, HashSet<string>>? _voucherVessels;

    private void OnFactionPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _voucherVessels = null;
    }

    private void AddVoucher(EntityPrototype prototype, string? company, HashSet<string> vessels)
    {
        if (!prototype.Components.TryGetComponent<ShipyardVoucherComponent>(_factionComponents, out var voucher) ||
            voucher.CompanyName != company)
            return;
        foreach (var id in voucher.Vessels)
            vessels.Add(id.Id);
    }

    /// <summary>The shipyard a faction's ships are sold from.</summary>
    private static ShipyardConsoleUiKey? FactionGroup(WGCrewFaction faction) => faction switch
    {
        WGCrewFaction.TSF => ShipyardConsoleUiKey.Security,
        WGCrewFaction.PDV => ShipyardConsoleUiKey.BlackMarket,
        WGCrewFaction.VG => ShipyardConsoleUiKey.Viper,
        WGCrewFaction.USSP => ShipyardConsoleUiKey.Ussp,
        WGCrewFaction.MMC => ShipyardConsoleUiKey.Mieyo,
        WGCrewFaction.ASF => ShipyardConsoleUiKey.Custom,
        _ => null,
    };

    /// <summary>
    /// Whether a faction's crew may start on a ship. Contractors buy what civilians do, and Caelestinus staff the staff and
    /// medical ships their job's ID opens. An MMC crew's ships go by the job's ID too, as at the MMC's shipyard.
    /// </summary>
    private bool IsFactionVessel(VesselPrototype vessel, WGCrewFaction faction, HashSet<string> catalog, string? job) => faction switch
    {
        WGCrewFaction.Contractors => vessel.Group != ShipyardConsoleUiKey.Sr && IsEligible(vessel, job),
        WGCrewFaction.Caelestinus => vessel.Group is ShipyardConsoleUiKey.Sr or ShipyardConsoleUiKey.Medical && IsEligible(vessel, job),
        _ => !vessel.Abstract && vessel.Price > 0 && FactionGroup(faction) is { } group && vessel.Group == group &&
             catalog.Contains(vessel.ID) && (faction != WGCrewFaction.MMC || HasVesselAccess(vessel, job)),
    };
}
