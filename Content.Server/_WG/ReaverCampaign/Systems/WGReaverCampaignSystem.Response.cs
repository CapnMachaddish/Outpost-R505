using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.ReaverCampaign.Components;
using Content.Shared._WG.ReaverCampaign;

namespace Content.Server._WG.ReaverCampaign.Systems;

public sealed partial class WGReaverCampaignSystem
{
    /// <summary>How soon a stronghold may send another sortie pack after one.</summary>
    private static readonly TimeSpan SortieCooldown = TimeSpan.FromMinutes(5);

    /// <summary>How far from a hub an attacker must be for a patrol called back to go out to it: twice the circle they fly.</summary>
    private const float ShellingRange = RecallRange * 2f;

    /// <summary>How far from its stronghold a sortie pack or a reinforcement that broke away may chase before it is called in.</summary>
    private const float SortieLeash = 6000f;

    /// <summary>
    /// A stronghold's answer to a fresh hit from a player ship or another campaign's: the patrols within two cells are called back to circle
    /// it, and with no reinforcement docked to break away a sortie pack is sent against the ship that hit it hardest,
    /// one at a time, five minutes apart. When no pack can be sent, one of the patrols called back goes for a ship that
    /// shells the hub from out of the others' reach.
    /// </summary>
    private void RespondToHit(Entity<WGReaverStrongholdComponent, WGEncounterComponent> stronghold, IReadOnlyCollection<EntityUid> fresh)
    {
        var (uid, comp, encounter) = stronghold;
        if (RecallPatrols(stronghold) > 0)
            comp.Recalled = true;

        var now = _timing.CurTime;
        if (!Running || Held || comp.Reinforcements.Count > 0 || comp.Sortie != null
            || Campaign is not { } campaign || !encounter.Ships.TryGetValue(comp.Lead, out var lead) || TerminatingOrDeleted(lead.Grid)
            || PickAttacker(comp, encounter, lead.Grid, fresh) is not { } attacker)
            return;

        var at = _transform.GetWorldPosition(attacker);
        if (Vector2.Distance(at, _transform.GetWorldPosition(lead.Grid)) > AttackerLeash)
            return;

        if (now < comp.NextSortie)
        {
            SendRecalled(campaign, lead.Grid, attacker, at);
            return;
        }

        comp.NextSortie = now + PatrolRetry;
        if (!TryLaunchPatrol(uid, out var pack) || !TryComp<WGReaverPatrolComponent>(pack, out var patrol)
            || !TryComp<WGEncounterComponent>(pack, out var packEncounter))
        {
            SendRecalled(campaign, lead.Grid, attacker, at);
            return;
        }

        patrol.Sortie = true;
        patrol.Route = new List<Vector2>();
        if (!StartIntercept(campaign, (pack, patrol, packEncounter), attacker, at, new List<Vector2>()))
        {
            _encounters.End(pack);
            return;
        }

        comp.Sortie = pack;
        comp.NextSortie = now + SortieCooldown;
        Log.Info($"Reaver stronghold {ToPrettyString(uid)} sent a sortie pack {ToPrettyString(pack)} against {ToPrettyString(attacker)}.");
    }

    /// <summary>
    /// Sends the nearest patrol called back to a hub after a ship that shells it from beyond the patrols' circle, one
    /// patrol to a ship. It goes back to circling the hub when the chase is over.
    /// </summary>
    private void SendRecalled(WGReaverCampaignPrototype campaign, EntityUid hub, EntityUid attacker, Vector2 at)
    {
        var centre = _transform.GetWorldPosition(hub);
        if (Vector2.Distance(at, centre) < ShellingRange || State() is not { Finished: false } state
            || state.InterceptCooldowns.ContainsKey(attacker))
            return;

        Entity<WGReaverPatrolComponent, WGEncounterComponent>? nearest = null;
        var best = AttackerLeash;
        foreach (var patrol in Patrols())
        {
            if (patrol.Comp1.Intercepting == attacker)
                return;

            if (!patrol.Comp1.Recalled || patrol.Comp1.Intercepting != null || DefendedHub(patrol.Comp1) != hub
                || !patrol.Comp2.Ships.TryGetValue(patrol.Comp1.Lead, out var lead) || TerminatingOrDeleted(lead.Grid))
                continue;

            var distance = Vector2.Distance(_transform.GetWorldPosition(lead.Grid), centre);
            if (distance > best)
                continue;

            best = distance;
            nearest = patrol;
        }

        if (nearest is { } sent)
            StartIntercept(campaign, sent, attacker, at, new List<Vector2>());
    }
}
