using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Crew who never fight panic through numob: the <see cref="ShelterTrait"/> gives them a wary state that an alarm
/// startles at its culprit, morale's flight runs them off with a cry (the trait's flee barks), and once out of reach
/// they cower (<c>MobCowerOperator</c>) until it calms. An alarm is a ship alert, a security incident, a stranger
/// seen aboard or the crew's answer to an attack (<see cref="AnswerAttack"/>).
/// </summary>
public sealed partial class WGCrewSystem
{
    [Dependency] private MobWarySystem _wary = default!;

    /// <summary>The numob trait of a crewman who never fights, added for <see cref="MobEngagement.Never"/>.</summary>
    public static readonly ProtoId<MobTraitPrototype> ShelterTrait = "WGShelter";

    private void InitializePanic()
    {
        SubscribeLocalEvent<WGCrewAlertEvent>(OnPanicAlert);
        SubscribeLocalEvent<WGCrewSecurityIncidentEvent>(OnPanicIncident);
    }

    private void OnPanicAlert(ref WGCrewAlertEvent args)
    {
        if (args.Hostiles.Length > 0)
            Panic(args.Grid, args.Group, args.Hostiles[0]);
    }

    private void OnPanicIncident(ref WGCrewSecurityIncidentEvent args)
    {
        Panic(args.Grid, args.Group, args.Visitor);
    }

    /// <summary>Panics every crewman of a crew aboard its ship who never fights, at the threat.</summary>
    public void Panic(EntityUid grid, string group, EntityUid threat)
    {
        if (TerminatingOrDeleted(threat))
            return;

        var query = EntityQueryEnumerator<WGCrewComponent, MobWaryComponent>();
        while (query.MoveNext(out var uid, out var crew, out _))
        {
            if (crew.Group == group && HomeGrid(uid, crew) == grid)
                Panic(uid, threat);
        }
    }

    /// <summary>Startles one crewman who never fights at the threat, so it runs from it and then cowers.</summary>
    public void Panic(EntityUid uid, EntityUid threat)
    {
        if (uid == threat || TerminatingOrDeleted(threat) || HasComp<ActorComponent>(uid) || !_mobs.IsAlive(uid)
            || !TryComp<MobWaryComponent>(uid, out var wary))
            return;

        _wary.Startle((uid, wary), threat, _transform.GetMapCoordinates(threat), true, false);
    }

    /// <summary>Whether a crewman who never fights is panicking: running from an alarm or cowering.</summary>
    public bool IsSheltering(EntityUid uid)
    {
        return _wary.GetState(uid) is MobWaryState.Flee or MobWaryState.Hold or MobWaryState.Fight;
    }
}
