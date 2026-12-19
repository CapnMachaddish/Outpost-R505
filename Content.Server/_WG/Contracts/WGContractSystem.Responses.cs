using System.Linq;
using Content.Shared._WG.Contracts;
using Content.Server._WG.Encounters.Components;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.Contracts;

/// <summary>Bench assignments share the original objects and disappear when their source ends.</summary>
public sealed partial class WGContractSystem
{
    private WGContract? Opponent(WGContract job) =>
        job.Opponent is { } id && Get(id) is { } other && other.Opponent == job.Id ? other : null;

    private bool Conflicted(NetUserId user, WGContract source)
    {
        var crew = _crews.CrewMembers(user);
        return source.Signatures == null || source.Signatures.Any(h => crew.Contains(h.User));
    }

    /// <summary>Responses have no separate spawn, deposit or board quota.</summary>
    private void PostResponse(WGContract source)
    {
        if (_proto.Index(source.Prototype).Response is not { } id || !_proto.TryIndex(id, out var template)
            || template.Objective is not WGContractResponse
            || !ContractorHomes().TryGetValue(template.Contractor, out var home))
            return;

        var response = new WGContract
        {
            Id = _nextId++,
            Prototype = id,
            Home = home,
            Reward = _random.Next(template.Reward.X, template.Reward.Y + 1),
            Duration = source.Duration,
            Deadline = source.Deadline,
            Opponent = source.Id,
        };
        source.Opponent = response.Id;
        _contracts.Add(response.Id, response);
        DispatchResponse(response);
    }

    /// <summary>Break the link first. Closing the other job may itself call End.</summary>
    private void CloseContest(WGContract job)
    {
        if (Opponent(job) is not { } other)
            return;

        job.Opponent = other.Opponent = null;
        if (other.Status == WGContractStatus.Offered)
            _contracts.Remove(other.Id);
        else if (job.Status == WGContractStatus.Completed)
            Fail(other, "wg-hollow-lost");
        else if (job.Signatures != null)
            Void(other, "wg-hollow-cancel");
    }

    /// <summary>Never expose the signers or the Grail. Track the hull, wreck or seized cargo.</summary>
    private MapCoordinates? ResponseLocation(WGContract job)
    {
        if (job.Prototype == WireRecovery)
            return WireFor(job)?.Ping;
        if (Opponent(job) is not { } source)
            return null;

        if (source.Shipment is { } shipment)
        {
            foreach (var crate in shipment)
            {
                if (!TerminatingOrDeleted(crate) && !OnStation(crate, source.Home) && Transform(crate).GridUid != source.FreightCarrier)
                    return _transform.GetMapCoordinates(crate);
            }

            return source.FreightCarrier is { } ship && !TerminatingOrDeleted(ship)
                ? _transform.GetMapCoordinates(ship) : null;
        }

        if (Objective(source) is WGContractRecovery)
        {
            foreach (var item in source.Items)
            {
                if (!TerminatingOrDeleted(item) && !OnStation(item, source.Home)
                    && TryComp<WGContractItemComponent>(item, out var tag) && !tag.Delivered)
                    return _transform.GetMapCoordinates(item);
            }

            return null;
        }

        return TrueSpot(source);
    }

    /// <summary>Guard the live target or physically return marked evidence. A stolen crate cannot earn guard time.</summary>
    private void CheckResponse(WGContract job)
    {
        if (job.Prototype == WireRecovery)
        {
            CheckWireRecovery(job);
            return;
        }

        if (Opponent(job) is not { } source || job.User is not { } user || Conflicted(user, source))
        {
            Void(job, "wg-hollow-cancel");
            return;
        }

        if ((source.EncounterEntity ?? source.FreightEncounter) is { } target && TryComp<WGEncounterComponent>(target, out var encounter)
            && _crews.CrewMembers(user).Any(member => AttackedTarget(encounter, member)))
        {
            Fail(job, "wg-hollow-friendly-fire");
            return;
        }

        var bodies = CrewBodies(job);
        if (source.Shipment != null || Objective(source) is WGContractRecovery)
        {
            foreach (var item in source.Shipment?.AsEnumerable() ?? source.Items)
            {
                if (TerminatingOrDeleted(item) || !OnStation(item, job.Home)
                    || Transform(item).GridUid == source.FreightCarrier && source.FreightCarrier != null
                    || !bodies.Any(b => OnStation(b, job.Home) && (_hands.IsHolding(b, item)
                        || source.Shipment != null && Near(b, _transform.GetMapCoordinates(item), 2f))))
                    continue;

                if (source.Shipment != null)
                    QueueDel(item);
                Complete(job);
                return;
            }

            if (source.Shipment == null || !source.Shipment.Any(crate => !TerminatingOrDeleted(crate)
                    && Transform(crate).GridUid == source.FreightCarrier))
                return;
        }

        var guard = source.FreightCarrier is { } ship && !TerminatingOrDeleted(ship)
            ? _transform.GetMapCoordinates(ship) : TrueSpot(source);
        if (guard is not { } at || !bodies.Any(b => Near(b, at, 450f)))
            return;

        job.Progress += CheckInterval;
        _dirty = true;
        if (job.Progress >= TimeSpan.FromMinutes(3))
            Complete(job);
    }
}
