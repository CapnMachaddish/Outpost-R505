using Content.Server._Mono.FireControl;
using Content.Shared._WG.Weapons.Ranged.Events;

namespace Content.Server._WG.Weapons.Ranged.Systems;

/// <summary>Lets the beams of fire-controlled ship guns pass through the ship they are mounted on.</summary>
public sealed partial class WGShipGunBeamSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FireControllableComponent, WGOwnHullBeamEvent>(OnOwnHullBeam);
    }

    private void OnOwnHullBeam(Entity<FireControllableComponent> ent, ref WGOwnHullBeamEvent args)
    {
        args.Passes = true;
    }
}
