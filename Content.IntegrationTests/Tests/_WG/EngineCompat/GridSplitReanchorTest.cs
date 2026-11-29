#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server.Singularity.EntitySystems;
using Content.Shared.Kitchen.Components;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._WG.EngineCompat;
using Content.Shared.Singularity.Components;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>
/// Since engine v292 a grid split moves each anchored entity with an unanchor and an anchor. What sits on a hull
/// section that breaks off keeps its state, as it did when a split raised only a re-anchor.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedWGReanchorSystem))]
public sealed class GridSplitReanchorTest
{
    [Test]
    public async Task BrokenOffSectionKeepsItsGunsMachinesAndContents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        EntityUid grid = default, gun = default, hardpoint = default, emitter = default, microwave = default, item = default;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CVars.GridSplitting, true);
            var created = maps.CreateGridEntity(map.MapId);
            grid = created.Owner;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 7; x++)
            {
                tiles.Add((new Vector2i(x, 0), map.Tile.Tile));
            }

            maps.SetTiles(grid, created.Comp, tiles);

            // Tiles 0 and 1 are the smaller piece once tile 2 is cut, so they leave for a new grid.
            gun = DrydockTest.SpawnAnchored(pair, grid, "WeaponTurretSunder", new Vector2i(0, 0));
            hardpoint = DrydockTest.SpawnAnchored(pair, grid, "HardpointEnergyHeavy", new Vector2i(0, 0));
            emitter = DrydockTest.SpawnAnchored(pair, grid, "Emitter", new Vector2i(1, 0));
            microwave = DrydockTest.SpawnAnchored(pair, grid, "KitchenMicrowave", new Vector2i(1, 0));
            item = em.SpawnEntity("Crowbar", new EntityCoordinates(grid, 1.5f, 0.5f));
            server.System<SharedContainerSystem>().Insert(item, em.GetComponent<MicrowaveComponent>(microwave).Storage);
            server.System<EmitterSystem>().SwitchOn(emitter, em.GetComponent<EmitterComponent>(emitter));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<HardpointAnchorableOnlyComponent>(gun).anchoredTo, Is.EqualTo(hardpoint),
                "Precondition: the hardpoint took the gun.");

            maps.SetTile(grid, em.GetComponent<MapGridComponent>(grid), new Vector2i(2, 0), Tile.Empty);

            var gunXform = em.GetComponent<TransformComponent>(gun);
            Assert.That(gunXform.GridUid, Is.Not.EqualTo(grid), "Cutting tile 2 did not split tiles 0 and 1 off.");
            Assert.Multiple(() =>
            {
                Assert.That(gunXform.Anchored, Is.True, "The gun fell off its hardpoint.");
                Assert.That(em.GetComponent<HardpointAnchorableOnlyComponent>(gun).anchoredTo, Is.EqualTo(hardpoint));
                Assert.That(em.GetComponent<HardpointComponent>(hardpoint).anchoring, Is.EqualTo(gun));
                Assert.That(em.GetComponent<TransformComponent>(hardpoint).GridUid, Is.EqualTo(gunXform.GridUid));
                Assert.That(em.GetComponent<EmitterComponent>(emitter).IsOn, Is.True, "The emitter switched off.");
                Assert.That(em.GetComponent<MicrowaveComponent>(microwave).Storage.Contains(item), Is.True,
                    "The microwave threw out its contents.");
                Assert.That(server.System<SharedWGReanchorSystem>().IsReanchoring(gun), Is.False);
            });

            // Deleting the map unanchors a filled microwave while its contents are terminating, which logs an error.
            em.DeleteEntity(item);
        });

        await pair.CleanReturnAsync();
    }
}
