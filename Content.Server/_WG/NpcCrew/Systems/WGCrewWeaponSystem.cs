using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// The crew's side of numob's weapons: drawing, holstering and the calls that go with them are numob's
/// (<see cref="MobInventorySystem.TryDraw"/>, with the crew's slots as <c>MobInventoryComponent.DrawSlots</c> from
/// CrewBody, and its Contact and Dry barks). The rules of engagement and cover are the Engage and Brace partials.
/// </summary>
public sealed partial class WGCrewWeaponSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewComponent, MobOverwatchAttemptEvent>(OnOverwatchAttempt);
    }
}
