#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.Numob;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Gravity;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Atmos;
using Content.Shared.CCVar;
using Content.Shared.Gravity;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>Setup the numob tests share: a floor under breathable air, mobs that run numob, frozen senses.</summary>
internal static class NumobTestKit
{
    /// <summary>An NF mercenary: the Mercenaries family, Soldier with SoldierMorale, Radio and a pistol.</summary>
    public const string Merc = "MobMercenarySoldierPistol";

    /// <summary>An anchored entity the default hazard set matches (DamageContacts), with no body to block a path.</summary>
    public const string Hazard = "WGTestNumobHazard";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestNumobHazard
  components:
  - type: Transform
    anchored: true
  - type: DamageContacts
    damage:
      types:
        Heat: 1
";

    /// <summary>A width by height floor from the test grid's origin, under breathable map air, with gravity if asked.</summary>
    public static void Floor(TestPair pair, TestMapData map, int width, int height, bool gravity = false)
    {
        var server = pair.Server;
        server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(Atmospherics.T20C));
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            }
        }

        server.System<SharedMapSystem>().SetAmbientLight(map.MapId, Color.White);
        server.System<SharedMapSystem>().SetTiles(map.Grid, map.Grid.Comp, tiles);
        if (!gravity)
            return;

        server.EntMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
        server.System<GravitySystem>().EnableGravity(map.Grid.Owner);
    }

    /// <summary>Fills the floor's tiles with room air, once the grid's atmosphere has taken them in a tick after laying.</summary>
    public static void FillAir(TestPair pair, TestMapData map)
    {
        var air = GroundCoverTest.Air(Atmospherics.T20C);
        foreach (var tile in pair.Server.EntMan.GetComponent<GridAtmosphereComponent>(map.Grid.Owner).Tiles.Values)
        {
#pragma warning disable RA0002 // A laid floor starts as vacuum; the test fills it as a room's air.
            tile.Air = air.Clone();
#pragma warning restore RA0002
        }
    }

    /// <summary>The centre of a tile of the test grid.</summary>
    public static EntityCoordinates Tile(TestMapData map, int x, int y)
    {
        return new EntityCoordinates(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));
    }

    /// <summary>Spawns a mob running numob: asleep, or awake with its planning off so only the test moves it.</summary>
    public static EntityUid Mob(IEntityManager entMan, string proto, EntityCoordinates at, bool awake = false)
    {
        var mob = entMan.SpawnAttachedTo(proto, at);
        var ai = entMan.EnsureComponent<NumobComponent>(mob);
        Assert.That(ai.Live, Is.True, $"{proto} did not run numob");
        var npc = entMan.System<NPCSystem>();
        if (entMan.TryGetComponent<HTNComponent>(mob, out var htn))
        {
            htn.Enabled = false;
            if (awake)
                npc.WakeNPC(mob, htn);
            else
                npc.SleepNPC(mob, htn);
        }

        return mob;
    }

    /// <summary>
    /// Has the mob notice any hostile in its sight range at its first look, for a test of what it does then. One that
    /// idles turns and strolls at random, and can walk out of range before it has noticed anybody.
    /// </summary>
    public static void SpotAtOnce(IEntityManager entMan, EntityUid mob)
    {
        if (!entMan.TryGetComponent<MobSensesComponent>(mob, out var senses))
            return;

        senses.VisionAngle = 360f;
        senses.NoticeNear = 0f;
        senses.NoticeFar = 0f;
    }

    /// <summary>Gives the mob a hostile it is in contact with and stops its own sense passes and replans.</summary>
    public static void Freeze(IEntityManager entMan, IGameTiming timing, EntityUid mob, EntityUid hostile, int guns = 0)
    {
        var senses = entMan.GetComponent<MobSensesComponent>(mob);
        var ai = entMan.System<NumobSystem>();
        var position = ai.Anchor(entMan.System<SharedTransformSystem>().GetMapCoordinates(hostile));
        senses.Hostile = hostile;
        senses.HostilePosition = position;
        senses.HostileDistance = 5f;
        senses.HostileVisible = true;
        senses.Hostiles = 1;
        senses.Guns = guns;
        senses.NextSense = timing.CurTime + TimeSpan.FromHours(1);
        senses.Rethink = false;
    }

    /// <summary>Runs the body with NPCs awake though no player is near them.</summary>
    public static async Task StayAwake(TestPair pair, Func<Task> body)
    {
        var cfg = pair.Server.ResolveDependency<IConfigurationManager>();
        await pair.Server.WaitPost(() => cfg.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, false));
        try
        {
            await body();
        }
        finally
        {
            await pair.Server.WaitPost(() => cfg.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, true));
        }
    }
}
