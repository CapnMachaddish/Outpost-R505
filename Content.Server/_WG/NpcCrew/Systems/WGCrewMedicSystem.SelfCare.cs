using Content.Server._WG.NpcCrew.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Player;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// A crewman hurt past <see cref="SelfCareCallDamage"/> counts as calling for a medic, so the ship's medics come to
/// it. Patching up its own minor wounds out of a fight is numob's calm treatment (<c>MobItemUseComponent.TreatsCalm</c>,
/// with its conjure cheat set by CrewBody).
/// </summary>
public sealed partial class WGCrewMedicSystem
{
    /// <summary>Damage past which a crewman counts as calling for a medic.</summary>
    private const float SelfCareCallDamage = 40f;

    /// <summary>A crewman hurt badly enough to want a medic, though still on its feet.</summary>
    private bool WantsMedic(EntityUid patient)
    {
        return HasComp<WGCrewComponent>(patient) && !HasComp<ActorComponent>(patient)
               && CompOrNull<DamageableComponent>(patient)?.TotalDamage > FixedPoint2.New(SelfCareCallDamage);
    }
}
