using System.Linq;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Shared._WG.Contracts;
using Robust.Shared.Player;

namespace Content.Server._WG.Contracts;

/// <summary>Evidence follows the act. A legal visit and passengers who aren't on the job never count.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>
    /// Notes who does the work of a private job and, on one with a victim, looks for live witnesses at the theft or terminal,
    /// away from the safe house. The lead's own crew never counts as a witness, whether they are on the job or not.
    /// </summary>
    private void ObserveCrime(WGContract job)
    {
        var victim = _proto.Index(job.Prototype).Victim != null;
        foreach (var body in CrewBodies(job))
        {
            if (OnStation(body, job.Home))
                continue;

            var at = _transform.GetMapCoordinates(body);
            var acting = Objective(job) switch
            {
                WGContractDownload => job.Targets.Any(t => !TerminatingOrDeleted(t) && Near(t, at, 3f)),
                WGContractBounty => job.EncounterEntity is { } encounter && TryComp<WGEncounterComponent>(encounter, out var battle)
                    && HolderOf(body) is { } gunner && AttackedTarget(battle, gunner.User),
                WGContractFence => job.Shipment?.Any(i => !TerminatingOrDeleted(i)
                    && Transform(i).GridUid != job.FreightCarrier && Near(i, at, 3f)) == true,
                WGContractSupply => job.Items.Any(i => !TerminatingOrDeleted(i) && Contents(i).Any() && Near(i, at, 3f)),
                _ => job.Items.Any(i => !TerminatingOrDeleted(i) && _hands.IsHolding(body, i)),
            };
            if (!acting)
                continue;

            if (HolderOf(body) is { } worker)
                job.Involved.Add(worker);
            if (!victim)
                continue;

            job.CrimeStarted = true;
            if (job.Witnessed)
                continue;

            var crew = _crews.CrewMembers(job.User!.Value);
            var actors = EntityQueryEnumerator<ActorComponent>();
            while (actors.MoveNext(out var witness, out var actor))
            {
                if (job.Signatures!.Any(h => h.User == actor.PlayerSession.UserId) || crew.Contains(actor.PlayerSession.UserId)
                    || !_mobState.IsAlive(witness) || HolderOf(witness) == null
                    || !_interaction.InRangeUnobstructed(witness, body, 6f, popup: false))
                    continue;

                job.Witnessed = true;
                foreach (var signer in job.Signatures!)
                    Tell(signer, Loc.GetString("wg-hollow-witness"));
                _dirty = true;
                break;
            }
        }
    }

    /// <summary>Only a crew already participating in the diversion can be tied to losing the hauler.</summary>
    private void CheckConvoyLoss(EntityUid encounter)
    {
        if (!TryComp<WGEncounterComponent>(encounter, out var operation))
            return;

        foreach (var job in _contracts.Values)
        {
            if (job.Signatures == null || job.FreightEncounter != encounter)
                continue;

            var attackers = job.Signatures.Where(h => AttackedTarget(operation, h.User)).ToList();
            if (attackers.Count == 0)
                continue;

            job.Involved.UnionWith(attackers);
            job.FreighterDestroyed = true;
            job.CrimeStarted = true;
        }
    }

    /// <summary>Use the encounter's combat credit, excluding accidental or excused fire.</summary>
    private static bool AttackedTarget(WGEncounterComponent encounter, Robust.Shared.Network.NetUserId user) =>
        encounter.Hits.TryGetValue(user, out var hits) && hits.Values.Sum() >= WGEncounterRewardSystem.MinimumHits;

    private int CrimeHeat(WGContract job, WGContractPrototype template)
    {
        var heat = template.Heat;
        if (template.Objective is WGContractBounty && template.Tier == 5)
            heat += 125_000;
        if (job.FreighterDestroyed)
            heat += 400_000;
        if (job.Witnessed)
            heat += 125_000;
        else if (template.Victim != null && template.Objective is WGContractRecovery or WGContractDownload or WGContractCourier)
            heat = heat * 3 / 4;

        return heat;
    }

    /// <summary>
    /// Quitting after a theft preserves its consequences without paying a reward. With no pay to share, the heat is the
    /// lead's and that of those who did the work, so a crewmate who took no part can't be left with it.
    /// </summary>
    private void ChargeUnfinished(WGContract job)
    {
        if (!job.CrimeStarted && job.Fenced.Count == 0 && !job.Started && job.Delivered == 0)
            return;

        foreach (var member in job.Signatures!)
        {
            if (member.User == job.User || job.Involved.Contains(member))
                SettleUnderground(job, member, 0);
        }
    }
}
