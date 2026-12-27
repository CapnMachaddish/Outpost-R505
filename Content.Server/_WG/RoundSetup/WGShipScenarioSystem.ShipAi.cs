using System.Linq;
using Content.Server._WG.Cyborgs;
using Content.Server.Silicons.Laws;
using Content.Server.Station.Systems;
using Content.Shared._WG.ShipAi;
using Content.Shared.Mind;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;

namespace Content.Server._WG.RoundSetup;

/// <summary>Finds a crew ship's AI core and wakes a player up in it.</summary>
public sealed partial class WGShipScenarioSystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private SiliconLawSystem _laws = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private WGAiCoreGhostRoleSystem _aiCores = default!;

    /// <summary>
    /// Finds a bolted-down core on the crew's ship that nobody has played yet, with the brain waiting in it. A core
    /// someone started in stays theirs for the round, even once they are gone.
    /// </summary>
    public bool TryGetFreeCore(int lobbyId, out EntityUid core, out EntityUid brain)
    {
        var grids = GetActiveGrids(lobbyId);
        var cores = EntityQueryEnumerator<StationAiCoreComponent, TransformComponent>();
        while (cores.MoveNext(out core, out var comp, out var xform))
        {
            if (!xform.Anchored || xform.GridUid is not { } grid || !grids.Contains(grid) || TerminatingOrDeleted(core) ||
                !_stationAi.TryGetHeld((core, comp), out brain) || HasComp<WGShipAiBrainComponent>(brain) ||
                _minds.TryGetMind(brain, out _, out _) || _aiCores.IsInBorg(brain))
                continue;

            return true;
        }

        core = default;
        brain = default;
        return false;
    }

    /// <summary>Puts a player's AI into the crew ship's free core, in place of the brain waiting there.</summary>
    /// <param name="owner">Whether the ship is theirs: an AI that owns its ship has no laws.</param>
    public EntityUid? WakeAi(int lobbyId, PlayerSpawningEvent args, bool owner)
    {
        if (!TryGetFreeCore(lobbyId, out var core, out var waiting) ||
            !_containers.TryGetContainer(core, StationAiCoreComponent.Container, out var seat))
            return null;

        Del(waiting);
        // The core takes its name from the brain as it goes in, so the brain is named first.
        var ai = _spawning.SpawnPlayerMob(Transform(core).Coordinates, args.Job, args.HumanoidCharacterProfile, args.Station, session: args.Session);
        // The job's own loadout can't be edited, so the name is the one the character's cyborgs go by.
        _aiCores.NameAfterPlayer(ai, args.HumanoidCharacterProfile);
        if (!_containers.Insert(ai, seat))
        {
            Log.Error($"{ToPrettyString(ai)} doesn't fit the core {ToPrettyString(core)}.");
            Del(ai);
            return null;
        }

        if (owner)
            _laws.SetLaws(new List<SiliconLaw>(), ai, silent: true);

        return ai;
    }
}
