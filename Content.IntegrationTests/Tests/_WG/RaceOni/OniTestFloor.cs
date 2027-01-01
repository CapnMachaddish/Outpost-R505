#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared.Atmos;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>A floor with air over it, and bodies that can stand about on it for a minute.</summary>
public static class OniTestFloor
{
    /// <summary>A strip of floor from tile -3 to 3 across and -1 to 1 deep.</summary>
    public static async Task<TestMapData> Lay(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });
        return map;
    }

    /// <summary>Gives the strip gravity, for whatever needs feet on the ground.</summary>
    public static async Task Ground(TestPair pair, TestMapData map)
    {
        await pair.Server.WaitPost(() =>
        {
            var gravity = pair.Server.EntMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            gravity.Enabled = true;
            gravity.Inherent = true;
            pair.Server.EntMan.Dirty(map.Grid.Owner, gravity);
        });
        await pair.RunTicksSync(5);
    }

    /// <summary>Turns a body to face east or west.</summary>
    public static void Face(IEntityManager entMan, EntityUid uid, bool east)
    {
        entMan.System<SharedTransformSystem>().SetWorldRotation(uid, new Vector2(east ? 1f : -1f, 0f).ToWorldAngle());
    }

    /// <summary>The middle of a tile.</summary>
    public static EntityCoordinates At(TestMapData map, int x, int y = 0)
    {
        return new EntityCoordinates(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));
    }

    /// <summary>Spawns a body that needs no breath and feels no pressure.</summary>
    public static EntityUid Body(IEntityManager entMan, string id, EntityCoordinates at)
    {
        var body = entMan.SpawnAttachedTo(id, at);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        return body;
    }
}
