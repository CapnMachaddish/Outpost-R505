using System.Linq;
using Robust.Shared.Random;
using Content.Server._WG.Encounters.Components;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.TradeGoods;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Offers tied to a staffed port or an actual freight shipment.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>A recipient is a live player at the port who has not signed for the job.</summary>
    private bool RecipientAt(WGContract contract, EntityUid station, EntityUid? parcel = null)
    {
        var actors = EntityQueryEnumerator<ActorComponent>();
        while (actors.MoveNext(out var mob, out var actor))
        {
            if (contract.Signatures?.Any(h => h.User == actor.PlayerSession.UserId) == true
                || !_mobState.IsAlive(mob) || HolderOf(mob) == null || !OnStation(mob, station))
                continue;

            if (parcel == null || _hands.IsHolding(mob, parcel))
                return true;
        }

        return false;
    }

    /// <summary>Choose cargo still on a real NPC hauler, keeping only the crates on that manifest.</summary>
    private bool PickShipment(WGContract job)
    {
        var shipments = new Dictionary<(EntityUid Grid, EntityUid Port), HashSet<EntityUid>>();
        var crates = EntityQueryEnumerator<WGTradeOriginComponent, TransformComponent>();
        while (crates.MoveNext(out var crate, out var origin, out var transform))
        {
            if (origin.Run == null || origin.Destination is not { } port || TerminatingOrDeleted(port)
                || transform.GridUid is not { } grid || !HasComp<WGEncounterGridComponent>(grid)
                || Name(grid) != origin.Run || _contracts.Values.Any(c => c.Shipment?.Contains(crate) == true))
                continue;

            shipments.GetOrNew((grid, port)).Add(crate);
        }

        if (shipments.Count == 0)
            return false;

        var route = _random.Pick(shipments.Keys.ToList());
        job.Shipment = shipments[route];
        job.FreightCarrier = route.Grid;
        job.FreightEncounter = Comp<WGEncounterGridComponent>(route.Grid).Encounter;
        job.FreightRun = Name(route.Grid);
        job.FreightPort = Name(route.Port);
        return true;
    }

    /// <summary>Remove stale offers before charging a deposit.</summary>
    private bool LostOpportunity(WGContract job)
    {
        if (job.Shipment != null)
            return job.Shipment.All(crate => TerminatingOrDeleted(crate));

        return _proto.Index(job.Prototype).Objective is WGContractCourier { HandDelivery: true }
            && (job.Destination is not { } station || TerminatingOrDeleted(station) || !RecipientAt(job, station));
    }

    /// <summary>Allow a brief gap between shifts. Refund the lead if nobody can receive the package.</summary>
    private bool CheckRecipients(WGContract job)
    {
        if (!LostOpportunity(job))
        {
            job.UnstaffedSince = null;
            return true;
        }

        job.UnstaffedSince ??= _timing.CurTime;
        if (_timing.CurTime - job.UnstaffedSince.Value >= TimeSpan.FromMinutes(3))
            Void(job, "wg-hollow-unstaffed");
        return false;
    }
}
