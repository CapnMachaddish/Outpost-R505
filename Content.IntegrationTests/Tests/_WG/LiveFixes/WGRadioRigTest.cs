#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Goobstation.Shared.StationRadio.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.DeviceLinking;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A radio rig plays on the radios of its own ship or station and stops only what it plays itself.</summary>
[TestFixture]
public sealed class WGRadioRigTest
{
    [Test]
    public async Task RigKeepsToItsShipTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var containers = entMan.System<SharedContainerSystem>();

        EntityUid ownRadio = default, otherRadio = default, ownPlayer = default, otherPlayer = default;
        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetCoordinates(other, new EntityCoordinates(map.MapUid, new Vector2(30f, 0f)));
            (ownRadio, ownPlayer) = Studio(map.Grid.Owner);
            (otherRadio, otherPlayer) = Studio(other.Owner);

            (EntityUid Radio, EntityUid Player) Studio(EntityUid grid)
            {
                for (var x = 0; x < 4; x++)
                    maps.SetTile(grid, entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(grid), new Vector2i(x, 0), map.Tile.Tile);

                EntityUid Machine(string proto, float x)
                {
                    var machine = entMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, new Vector2(x, 0.5f)));
                    entMan.System<PowerReceiverSystem>().SetNeedsPower(machine, false);
                    return machine;
                }

                var player = Machine("VinylPlayer", 0.5f);
                var rig = Machine("StationRadioRig", 1.5f);
                var studio = Machine("StationRadioServer", 2.5f);
                var links = entMan.System<SharedDeviceLinkSystem>();
                links.SaveLinks(null, player, rig, new List<(string source, string sink)> { ("VinylPlayerPort", "StationRadioRigPort") });
                links.SaveLinks(null, studio, rig, new List<(string source, string sink)> { ("StationRadioServerPort", "StationRadioRigPort") });
                return (Machine("StationRadioReceiver", 3.5f), player);
            }
        });
        await server.WaitRunTicks(60);

        EntityUid? Source(EntityUid radio) => entMan.GetComponent<StationRadioReceiverComponent>(radio).WGSource;

        EntityUid Play(EntityUid player)
        {
            var disk = entMan.SpawnAttachedTo("CdDiskDanitosBurritos", entMan.GetComponent<TransformComponent>(player).Coordinates);
            Assert.That(containers.Insert(disk, containers.GetContainer(player, "vinyl")), Is.True);
            return disk;
        }

        await server.WaitAssertion(() =>
        {
            var disk = Play(ownPlayer);
            Assert.That(Source(ownRadio), Is.EqualTo(ownPlayer), "A rig doesn't play on its own ship's radio.");
            Assert.That(Source(otherRadio), Is.Null, "A rig plays on another ship's radio.");

            Play(otherPlayer);
            Assert.That(Source(otherRadio), Is.EqualTo(otherPlayer));
            containers.Remove(disk, containers.GetContainer(ownPlayer, "vinyl"));
            Assert.That(Source(ownRadio), Is.Null, "Taking the record out didn't stop the radio.");
            Assert.That(Source(otherRadio), Is.EqualTo(otherPlayer), "Taking a record out stopped another ship's radio.");
        });

        await pair.CleanReturnAsync();
    }
}
