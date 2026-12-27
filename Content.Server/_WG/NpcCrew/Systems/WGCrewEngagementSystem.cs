using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Robust.Shared.Player;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// The crew's answers to numob's engagement questions: whether a crewman may start a fight
/// (<see cref="MobMayFightEvent"/>), whether its ship lets an attacker off (<see cref="MobForgiveAttackerEvent"/>) and
/// who keeps its grudge: numob's (<see cref="WGCrewSystem.Remember"/>), never upstream retaliation's memory
/// (<see cref="MobRetaliateEvent"/>).
/// </summary>
public sealed partial class WGCrewEngagementSystem : EntitySystem
{
    [Dependency] private WGCrewSecuritySystem _security = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobMayFightEvent>(OnMayFight);
        SubscribeLocalEvent<MobForgiveAttackerEvent>(OnForgive);
        SubscribeLocalEvent<MobRetaliateEvent>(OnRetaliate);
    }

    /// <summary>
    /// Never-crew never fight; the rest only at a live threat that security flagged or that provoked it. A hand on a
    /// repair fights only a hostile it sees.
    /// </summary>
    private void OnMayFight(ref MobMayFightEvent ev)
    {
        if (!HasComp<WGCrewComponent>(ev.Mob))
            return;

        ev.Allowed = !_work.RepairsThrough(ev.Mob)
                     && _crew.GetEngagement(ev.Mob) != MobEngagement.Never
                     && _weapons.HasLiveThreat(ev.Mob)
                     && (_security.HasThreat(ev.Mob) || _weapons.Provoked(ev.Mob));
    }

    private void OnForgive(ref MobForgiveAttackerEvent ev)
    {
        if (!ev.Forgiven && HasComp<WGCrewComponent>(ev.Mob) && _crew.Forgives(ev.Mob, ev.Attacker))
            ev.Forgiven = true;
    }

    /// <summary>A crewman run by the AI holds its grudge in numob, whoever hurt or disarmed it.</summary>
    private void OnRetaliate(ref MobRetaliateEvent ev)
    {
        if (ev.Handled || !HasComp<WGCrewComponent>(ev.Mob) || HasComp<ActorComponent>(ev.Mob))
            return;

        _crew.Remember(ev.Mob, ev.Attacker);
        ev.Handled = true;
    }
}
