#nullable enable
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Grid stasis pauses what is on a station nobody is near; its contract board, pads and chits still have to be found.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractStasisTest
{
    [Test]
    public async Task AStationInStasisStillHandsOutItsWork()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var meta = entMan.System<MetaDataSystem>();

        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            var hokkaido = ContractFlowTest.Station(server, map, new Vector2(0f, 3000f), "Hokkaido");
            entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Stasis Contractor");
            minds.TransferTo(mind.Owner, mob);
            var holder = contracts.HolderOf(mob)!.Value;

            // Long enough for a pad as far from the board as an errand asks.
            var grid = ContractFlowTest.Largest(server, hokkaido);
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 6; x < 30; x++)
            {
                for (var y = 0; y < 6; y++)
                {
                    maps.SetTile(grid, gridComp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            var board = entMan.SpawnAttachedTo("WGContractBoardMMC", new EntityCoordinates(grid, 1.5f, 1.5f));
            var near = entMan.SpawnAttachedTo("WGContractCargoPad", new EntityCoordinates(grid, 2.5f, 4.5f));
            var far = entMan.SpawnAttachedTo("WGContractCargoPad", new EntityCoordinates(grid, 27.5f, 1.5f));
            var chit = entMan.SpawnAttachedTo("WGContractChitCentral", new EntityCoordinates(grid, 3.5f, 2.5f));
            entMan.GetComponent<WGContractChitComponent>(chit).Holder = holder;

            // What stasis does to a station's contents.
            foreach (var asleep in new[] { board, near, far, chit })
            {
                meta.SetEntityPaused(asleep, true);
            }

            var offer = contracts.PostOffer("WGContractMmcOpsErrandParts");
            Assert.That(offer, Is.Not.Null, "No errand was posted for a station in stasis, as its pads were not found.");
            Assert.That(contracts.BoardFor(offer!.Id, mob), Is.EqualTo(board), "The board of a station in stasis was not found.");
            Assert.That(contracts.ForceAccept(mob, offer.Id, board), Is.True, "The errand could not be started on a station in stasis.");
            Assert.That(offer.Pad, Is.EqualTo(far), "The errand did not go to the pad far enough from its board.");
            Assert.That(offer.Items, Has.Count.EqualTo(offer.Count), "The errand's packages were not handed out.");

            contracts.RenameCharacter(holder, "Renamed Contractor");
            Assert.That(entMan.GetComponent<WGContractChitComponent>(chit).Holder!.Value.Character, Is.EqualTo("Renamed Contractor"),
                "A chit on a station in stasis did not follow its holder's rename.");
        });

        await pair.CleanReturnAsync();
    }
}
