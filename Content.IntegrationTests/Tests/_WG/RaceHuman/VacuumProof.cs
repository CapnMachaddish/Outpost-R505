using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceHuman;

/// <summary>Keeps a body awake on the airless test map.</summary>
public static class VacuumProof
{
    /// <summary>Godmode alone doesn't stop a brain running out of air.</summary>
    public static void Protect(IEntityManager entMan, EntityUid body)
    {
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        entMan.System<SharedGodmodeSystem>().EnableGodmode(body);
    }
}
