using Content.Server.Atmos.Components;
using Content.Server.Shuttles.Systems;
using Content.Server._Mono.GridClaimer; // WOLFGATE(AsteroidMining)
using Content.Server._WG.AsteroidMining; // WOLFGATE(AsteroidMining)
using Content.Server.Worldgen.Components.Debris; // WOLFGATE(Performance)
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;

namespace Content.Server.Atmos.EntitySystems;

/// <summary>
/// Handles automatically adding a grid atmosphere to grids that become large enough, allowing players to build shuttles
/// with a sealed atmosphere from scratch.
/// </summary>
public sealed partial class AutomaticAtmosSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphereSystem = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MapGridComponent, MassDataChangedEvent>(OnMassDataChanged);
    }

    private void OnMassDataChanged(Entity<MapGridComponent> ent, ref MassDataChangedEvent ev)
    {
        if (_atmosphereSystem.HasAtmosphere(ent))
            return;

        if (HasComp<WGAsteroidGridComponent>(ent) // WOLFGATE(AsteroidMining): asteroid rocks are airless; atmos per rock grid is wasted work
            && !(TryComp<ClaimableGridComponent>(ent, out var claim) && claim.Claimed)) // WOLFGATE(AsteroidMining): a claimed rock is someone's base
            return;

        if (HasComp<OwnedDebrisComponent>(ent)) // WOLFGATE(Performance): unclaimed wrecks never need an atmosphere
            return;

        // We can't actually count how many tiles there are efficiently, so instead estimate with the mass.
        if (ev.NewMass / ShuttleSystem.TileDensityMultiplier >= 7.0f)
        {
            AddComp<GridAtmosphereComponent>(ent);
            Log.Info($"Giving grid {ent} GridAtmosphereComponent.");
        }

        // It's not super important to remove it should the grid become too small again.
        // If explosions ever gain the ability to outright shatter grids, do rethink this.

        return;
    }
}
