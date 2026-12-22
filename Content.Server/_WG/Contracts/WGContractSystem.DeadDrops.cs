using System.Linq;
using Content.Server._WG.CodaSites;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Shared._Crescent.Dispenser;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Verbs;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>A private handoff stays bound to the port where the chute was selected.</summary>
internal readonly record struct WGDeadDrop(EntityUid Chute, EntityUid Grid);

/// <summary>Private alternate handoffs rotate between real cargo ports, independently of the public smuggling leak.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGTradeSectorSystem _tradeSector = default!;
    private EntityUid? _lastDropGrid;

    /// <summary>Choose a port once per assignment. Keep Central clear for Bench recoveries.</summary>
    private WGDeadDrop? PickDeadDrop()
    {
        var central = StationOf("Frontier");
        var ports = _tradeSector.OpenChutes()
            .Where(c => !HasComp<WGCodaSiteGridComponent>(c.Grid) && !HasComp<WGContrabandDropExemptComponent>(c.Grid)
                && !HasComp<ShipOwnershipComponent>(c.Grid) && !OnStation(c.Chute, central)
                && c.Dispenser.Inventory.ContainsKey("WGTradeGoodContraband"))
            .GroupBy(c => c.Grid).ToList();
        if (ports.Count == 0)
            return null;
        if (ports.Count > 1)
            ports.RemoveAll(p => p.Key == _lastDropGrid);

        var port = _random.Pick(ports);
        _lastDropGrid = port.Key;
        return new WGDeadDrop(port.First().Chute, port.Key);
    }

    private bool DropOpen(WGDeadDrop drop) =>
        !TerminatingOrDeleted(drop.Chute) && HasComp<DispenserComponent>(drop.Chute)
        && Transform(drop.Chute) is { Anchored: true } transform && transform.GridUid == drop.Grid;

    /// <summary>Only the signed crew or the bearer learns the alternate coordinates.</summary>
    private string DropDirections(WGDeadDrop drop)
    {
        var at = _transform.GetMapCoordinates(drop.Chute);
        return Loc.GetString("wg-hollow-drop-point", ("port", Name(drop.Grid)),
            ("x", (int) Math.Round(at.X)), ("y", (int) Math.Round(at.Y)));
    }

    private bool AtDeadDrop(EntityUid item, WGDeadDrop drop) =>
        DropOpen(drop) && Transform(item).GridUid == drop.Grid
        && Near(item, _transform.GetMapCoordinates(drop.Chute), 2.5f);

    /// <summary>Unlisted freight is accepted only from someone on the job, with the correct seal and drop.</summary>
    internal bool TakesDropFreight(EntityUid chute, EntityUid crate, EntityUid seller) =>
        TryComp<WGTradeOriginComponent>(crate, out var origin) && origin.Run != null
        && HolderOf(seller) is { } who && FreightJob(who, crate)?.DeadDrop is { } drop
        && drop.Chute == chute && DropOpen(drop);

    private WGContract? FreightJob(WGContractHolder who, EntityUid crate) =>
        _contracts.Values.FirstOrDefault(c => c.Status == WGContractStatus.Active && c.Signatures?.Contains(who) == true
            && Objective(c) is WGContractFence && (c.Shipment == null || c.Shipment.Contains(crate)));

    private void OnCashOutVerb(Entity<DispenserComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || _hands.GetActiveItem(user) is not { } token
            || !_wires.TryGetValue(token, out var wire) || wire.Drop is not { } drop || drop.Chute != ent.Owner || !DropOpen(drop)
            || !Live(wire) || !IsIndependent(user) || HolderOf(user) is not { } who || who.User == wire.Owner.User)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-wire-redeem"),
            Act = () => StartLaundering(ent.Owner, user, who),
        });
    }
}
