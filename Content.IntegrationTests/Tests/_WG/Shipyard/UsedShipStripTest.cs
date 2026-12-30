#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Traders;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>When a copy fails over one bad component, only that component is stripped from the hull.</summary>
[TestFixture]
public sealed class UsedShipStripTest
{
    private const string Backpack = "ClothingBackpack";
    private const string Item = "Crowbar";

    [Test]
    public async Task StorageSurvivesTheStrip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var storages = entMan.System<SharedStorageSystem>();
        var shipyard = entMan.System<ShipyardSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
            var coords = new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f));

            var backpack = entMan.SpawnAttachedTo(Backpack, coords);
            for (var i = 0; i < 2; i++)
            {
                Assert.That(storages.Insert(backpack, entMan.SpawnAttachedTo(Item, coords), out _, playSound: false), Is.True);
            }

            var paper = entMan.SpawnAttachedTo("Paper", coords);
            entMan.AddComponent<WGUnsavableTestComponent>(paper).Broken = 2;

            // The engine logs the component that failed as an error, which is right live but fails a test.
            var failureLevel = pair.ServerLogHandler.FailureLevel;
            pair.ServerLogHandler.FailureLevel = null;
            var saved = shipyard.TrySaveShip(grid.Owner, out var data);
            pair.ServerLogHandler.FailureLevel = failureLevel;

            Assert.That(saved, Is.True, "The ship should still copy.");
            Assert.That(entMan.HasComponent<WGUnsavableTestComponent>(paper), Is.False, "The bad component should have come off.");
            Assert.That(entMan.HasComponent<StorageComponent>(backpack), Is.True, "The backpack's storage was stripped with it.");

            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), Is.True, "The copy should load.");
            var stored = new List<int>();
            var aboard = entMan.GetComponent<TransformComponent>(loaded!.Value).ChildEnumerator;
            while (aboard.MoveNext(out var child))
            {
                if (entMan.TryGetComponent<StorageComponent>(child, out var storage))
                    stored.Add(storage.StoredItems.Count);
            }

            Assert.That(stored, Is.EqualTo(new[] { 2 }), "The copy's backpack should hold both items.");
            entMan.DeleteEntity(loaded.Value);
            entMan.DeleteEntity(grid.Owner);
        });

        await pair.CleanReturnAsync();
    }
}
