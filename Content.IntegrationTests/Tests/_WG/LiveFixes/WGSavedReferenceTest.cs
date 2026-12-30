#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Store.Components;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._Onyx.Targeting;
using Content.Shared.Access.Components;
using Content.Shared.StationRecords;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A saved ship keeps no reference to something outside it, which logged an error on every load.</summary>
[TestFixture]
public sealed class WGSavedReferenceTest
{
    /// <summary>References to a deleted entity don't reach the save, and an item's resale price still does.</summary>
    [Test]
    public async Task OutsideReferencesAreNotSaved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var shipyard = entMan.System<ShipyardSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
            var coords = new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f));
            var gone = entMan.Spawn(null, MapCoordinates.Nullspace);

            var item = entMan.SpawnAttachedTo("Paper", coords);
            entMan.EnsureComponent<TargetingSnapshotComponent>(item).Shooter = gone;
            entMan.EnsureComponent<WGCrewPropertyComponent>(item).Grid = gone;
            var purchase = entMan.EnsureComponent<VendingMachinePurchaseComponent>(item);
            purchase.PurchaseGrid = gone;
            purchase.OriginalPurchasePrice = 42;
            entMan.EnsureComponent<AccessReaderComponent>(item).AccessKeys.Add(new StationRecordKey(1, gone));
#pragma warning disable RA0002
            var refund = entMan.EnsureComponent<StoreRefundComponent>(item);
            refund.StoreEntity = gone;
#pragma warning restore RA0002
            entMan.DeleteEntity(gone);

            Assert.That(shipyard.TrySaveShip(grid.Owner, out var data), Is.True);
            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), Is.True);

#pragma warning disable RA0002
            refund.StoreEntity = null;
#pragma warning restore RA0002

            var copy = Children(entMan, loaded!.Value).Single(entMan.HasComponent<VendingMachinePurchaseComponent>);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<VendingMachinePurchaseComponent>(copy).OriginalPurchasePrice, Is.EqualTo(42));
                Assert.That(entMan.GetComponent<AccessReaderComponent>(copy).AccessKeys, Is.Empty);
                Assert.That(entMan.HasComponent<TargetingSnapshotComponent>(copy), Is.False);
                Assert.That(entMan.HasComponent<WGCrewPropertyComponent>(copy), Is.False);
                Assert.That(entMan.HasComponent<StoreRefundComponent>(copy), Is.False);
            });

            entMan.DeleteEntity(loaded.Value);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A chamber whose round is deleted is empty, in the revolver and in a saved copy of it.</summary>
    [Test]
    public async Task DeletedRevolverRoundIsNotSaved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var shipyard = entMan.System<ShipyardSystem>();
        var guns = entMan.System<SharedGunSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
            var coords = new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f));
            var revolver = entMan.SpawnAttachedTo("WeaponRevolverPython", coords);
            var comp = entMan.GetComponent<RevolverAmmoProviderComponent>(revolver);
            guns.EmptyRevolver(revolver, comp);

            var round = entMan.SpawnAttachedTo(comp.FillPrototype, coords);
            Assert.That(guns.TryRevolverInsert(revolver, comp, round, null), Is.True, "The round would not load.");
            Assert.That(comp.AmmoSlots, Does.Contain((EntityUid?) round));
            entMan.DeleteEntity(round);

            Assert.That(comp.AmmoSlots.All(slot => slot == null), "The revolver still points at the deleted round.");
            Assert.That(comp.Chambers.All(chamber => chamber == null), "The deleted round's chamber still reads as loaded.");

            Assert.That(shipyard.TrySaveShip(grid.Owner, out var data), Is.True);
            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), Is.True);
            Assert.That(Children(entMan, loaded!.Value).Count(entMan.HasComponent<RevolverAmmoProviderComponent>), Is.EqualTo(1));

            entMan.DeleteEntity(loaded.Value);
        });

        await pair.CleanReturnAsync();
    }

    private static List<EntityUid> Children(IEntityManager entMan, EntityUid parent)
    {
        var found = new List<EntityUid>();
        var children = entMan.GetComponent<TransformComponent>(parent).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            found.Add(child);
        }

        return found;
    }
}
