using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Shared._WG.NpcCrew;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>The crewman's duty is one of those listed, or with <see cref="Invert"/> none of them.</summary>
[NumobRequires(typeof(WGCrewComponent))]
public sealed partial class WGCrewDutyPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>Duties from <see cref="Content.Shared._WG.NpcCrew.WGCrewDuties"/>.</summary>
    [DataField(required: true)]
    public HashSet<string> Duties = new();

    [DataField]
    public bool Invert;

    /// <summary>
    /// A pilot or gunner with no console to man does not count as on that duty, so it is free for what else needs
    /// doing. A console under another ship's fire still counts: it braves it while fit.
    /// </summary>
    [DataField]
    public bool NeedsConsole;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return _entManager.TryGetComponent<WGCrewComponent>(owner, out var crew)
            && (Duties.Contains(crew.Duty) && (!NeedsConsole || HasConsole(owner, crew))) != Invert;
    }

    private bool HasConsole(EntityUid owner, WGCrewComponent crew)
    {
        WGCrewConsole? kind = crew.Duty switch
        {
            WGCrewDuties.Pilot => WGCrewConsole.Helm,
            WGCrewDuties.Gunnery => WGCrewConsole.Gunnery,
            _ => null,
        };
        if (kind is not { } console)
            return true;

        var duty = WGCrewConsoles.Duty(_entManager.EntitySysManager, console);
        if (duty.AtConsole(owner))
            return true;

        return duty.TryFindConsole(owner, true, out _);
    }
}
