using Content.Server._DV.Planet;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server.Parallax;
using Content.Shared._DV.Planet;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shards;

/// <summary>A square piece of a planet's surface.</summary>
public sealed partial class WGShardPlanetSource : WGShardSource
{
    private const int ChunkSize = 8;

    [DataField(required: true)]
    public ProtoId<PlanetPrototype> Planet;

    public override IEnumerable<EntityUid> Make(IEntityManager entMan, int seed, int half)
    {
        var biomes = entMan.System<BiomeSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var map = entMan.System<PlanetSystem>().SpawnPlanet(Planet, runMapInit: false);
        var ground = new Entity<BiomeComponent, MapGridComponent>(map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map));
        biomes.SetSeed(map, ground.Comp1, seed);
        maps.SetPaused(map, true);
        maps.InitializeMap(map, unpause: false);
        yield return map;

        var edge = (half + ChunkSize - 1) / ChunkSize * ChunkSize;
        for (var x = -edge; x < edge; x += ChunkSize)
        for (var y = -edge; y < edge; y += ChunkSize)
        {
            biomes.WgLoadChunk(ground, new Vector2i(x, y), hold: false);
            yield return map;
        }

        // From here on the zone is what stands on it, whatever the biome would grow.
        biomes.SetEnabled((map, ground.Comp1), false);
        biomes.WgForgetLaid((map, ground.Comp1));
        Dress(entMan, map);
        yield return map;
    }

    public override void Dress(IEntityManager entMan, EntityUid map)
    {
        // Without it, air would be simulated on every tile of the zone and not only on what is built.
        entMan.System<WGTerrainAtmosphereSystem>().AddTo(map, surface: true);
        entMan.System<WGPlanetWeatherSystem>().LightNights(map);
    }
}
