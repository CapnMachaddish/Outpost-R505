using System.Linq;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>Bench assignments share the original objects and disappear when their source ends.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGEncounterZoneSystem _zones = default!;

    /// <summary>The company Judges and their ships fly for.</summary>
    private const string BenchCompany = "WGJudges";

    private WGContract? Opponent(WGContract job) =>
        job.Opponent is { } id && Get(id) is { } other && other.Opponent == job.Id ? other : null;

    private bool Conflicted(NetUserId user, WGContract source)
    {
        var crew = _crews.CrewMembers(user);
        return source.Signatures == null || source.Signatures.Any(h => crew.Contains(h.User));
    }

    /// <summary>The Bench job posted against a private one, or null for none: the Bench protects no ship that fires on its Judges.</summary>
    private ProtoId<WGContractPrototype>? ResponseTo(WGContract source)
    {
        return Objective(source) is WGContractBounty && source.Encounter is { } target && FiresOnJudges(target)
            ? null
            : _proto.Index(source.Prototype).Response;
    }

    /// <summary>Whether any ship of an encounter attacks a Judge's ship that hasn't fired on it.</summary>
    public bool FiresOnJudges(ProtoId<WGEncounterPrototype> id)
    {
        return _proto.Index(id).Ships.Any(ship => ship.Hunt || ship.Extort != null || ship.Abduct != null
            || ship.AttackRange > 0f && !ship.NpcTargetsOnly && ship.ZoneTargets switch
            {
                WGEncounterZoneTargets.Interrogate => false,
                WGEncounterZoneTargets.AtWar => ship.Company is { } company && _zones.AtWar(company, BenchCompany),
                _ => true,
            });
    }

    /// <summary>Responses have no separate spawn, deposit or board quota.</summary>
    private void PostResponse(WGContract source)
    {
        if (ResponseTo(source) is not { } id || !_proto.TryIndex(id, out var template)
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

        // Read before the private job's cleanup takes its evidence out of the world.
        var held = job.Signatures != null && job.Status is WGContractStatus.Abandoned or WGContractStatus.Failed ? HeldEvidence(job, other) : null;
        job.Opponent = other.Opponent = null;
        // With the response over, its target runs from those ships like any other.
        if (GuardedEncounter(job.Signatures == null ? other : job) is { } guarded)
            guarded.Guards.Clear();
        if (other.Status == WGContractStatus.Offered)
            _contracts.Remove(other.Id);
        else if (job.Status == WGContractStatus.Completed)
            Fail(other, "wg-hollow-lost");
        else if (held is { } evidence)
            AwardContest(other, evidence);
        else if (job.Signatures != null)
            Void(other, "wg-hollow-cancel");
    }

    /// <summary>
    /// A marked item of a private job that a living responder has on them, in hand, in a bag or in tow; null for none.
    /// A crate still aboard its hauler was never stolen, so it doesn't count.
    /// </summary>
    private EntityUid? HeldEvidence(WGContract source, WGContract response)
    {
        if (response.Status != WGContractStatus.Active || source.Shipment == null && Objective(source) is not WGContractRecovery)
            return null;

        var bodies = CrewBodies(response);
        foreach (var item in source.Shipment?.AsEnumerable() ?? source.Items)
        {
            if (TerminatingOrDeleted(item) || TryComp<WGContractItemComponent>(item, out var tag) && tag.Delivered
                || source.FreightCarrier is { } ship && Transform(item).GridUid == ship)
                continue;

            // A crate too big to carry is pulled.
            if (TryComp<PullableComponent>(item, out var pulled) && pulled.Puller is { } puller && bodies.Contains(puller))
                return item;

            for (var at = Transform(item).ParentUid; at.IsValid(); at = Transform(at).ParentUid)
            {
                if (bodies.Contains(at))
                    return item;
            }
        }

        return null;
    }

    /// <summary>The other side gave up or ran out of time while a responder had the evidence: the response is done, at full pay.</summary>
    private void AwardContest(WGContract response, EntityUid evidence)
    {
        foreach (var body in CrewBodies(response))
        {
            if (HolderOf(body) is { } responder)
                Tell(responder, Loc.GetString("wg-hollow-conceded"));
        }

        // The Bench takes it, as when it is handed in.
        QueueDel(evidence);
        Complete(response);
    }

    /// <summary>The encounter a response to a private job looks after: its target or its freighter.</summary>
    private WGEncounterComponent? GuardedEncounter(WGContract source) =>
        CompOrNull<WGEncounterComponent>(source.EncounterEntity ?? source.FreightEncounter);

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

        if (GuardedEncounter(source) is { } encounter)
        {
            var guards = _crews.CrewMembers(user);
            if (guards.Any(member => AttackedTarget(encounter, member)))
            {
                Fail(job, "wg-hollow-friendly-fire");
                return;
            }

            // A target that runs from strangers lets its own guards keep up.
            encounter.Guards.Clear();
            encounter.Guards.UnionWith(guards);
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
