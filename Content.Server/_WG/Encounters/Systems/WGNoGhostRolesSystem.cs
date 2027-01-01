using Content.Server._WG.Encounters.Components;
using Content.Server.Ghost.Roles.Components;

namespace Content.Server._WG.Encounters.Systems;

/// <summary>
/// Keeps a hull marked <see cref="WGNoGhostRolesComponent"/> free of ghost roles: one that appears there later, such as
/// the brain of a vessel AI core a ship repair rebuilds, is taken off as it is set up, in the tick it spawns, before
/// any ghost can join its raffle or take it.
/// </summary>
public sealed class WGNoGhostRolesSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GhostTakeoverAvailableComponent, MapInitEvent>(OnTakeoverMapInit);
    }

    private void OnTakeoverMapInit(Entity<GhostTakeoverAvailableComponent> ent, ref MapInitEvent args)
    {
        if (Transform(ent).GridUid is not { } grid || !HasComp<WGNoGhostRolesComponent>(grid))
            return;

        // Deferred, as map init is still running on the entity; the shutdown, which takes the role off the list, is not.
        RemCompDeferred<GhostTakeoverAvailableComponent>(ent);
        RemCompDeferred<GhostRoleComponent>(ent);
    }
}
