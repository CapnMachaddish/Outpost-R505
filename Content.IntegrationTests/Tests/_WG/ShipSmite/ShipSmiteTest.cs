#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.ShipSmite;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Gravity;
using Content.Shared._Mono.Ships.Components;
using Content.Shared.Buckle;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.ShipSmite;

/// <summary>
/// The ship smite throws what is loose on a ship, but not what is anchored, someone buckled in or anything that would
/// leave the deck, and refuses anything but a ship.
/// </summary>
[TestFixture]
[TestOf(typeof(WGShipSmiteSystem))]
public sealed class ShipSmiteTest
{
    [Test]
    public async Task ThrowsLooseItemsOnShipsOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var smites = server.System<WGShipSmiteSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        // Far enough from every edge that all of it can be thrown any way.
        var middle = new Vector2(12.5f, 12.5f);
        var anchoredAt = middle + new Vector2(0f, 3f);
        var seatAt = middle - new Vector2(0f, 3f);
        EntityUid item = default, chair = default, seat = default, person = default;

        await server.WaitAssertion(() =>
        {
            LayDeck(pair, grid, 25);
            item = entMan.SpawnAttachedTo("Crowbar", new EntityCoordinates(grid, middle));
            chair = entMan.SpawnAttachedTo("Chair", new EntityCoordinates(grid, anchoredAt));
            seat = entMan.SpawnAttachedTo("ChairOfficeDark", new EntityCoordinates(grid, seatAt));
            person = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, seatAt));
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(person, person, seat), "Precondition: the person is buckled in.");
        });
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(chair).Anchored, "Precondition: the chair is anchored.");
            Assert.That(entMan.GetComponent<TransformComponent>(seat).Anchored, Is.False, "Precondition: the office chair is loose.");
            Assert.That(smites.TryShake(grid, out var refusal), Is.False, "A grid nothing marks as a ship was shaken.");
            Assert.That(refusal, Is.Not.Null);

            entMan.EnsureComponent<VesselComponent>(grid).VesselId = "Guppy";
            entMan.EnsureComponent<WGTradeStationComponent>(grid);
            Assert.That(smites.TryShake(grid, out _), Is.False, "A station was shaken.");
            Assert.That(entMan.HasComponent<WGShipSmiteComponent>(grid), Is.False);
            entMan.RemoveComponent<WGTradeStationComponent>(grid);

            Assert.That(smites.TryShake(grid, out _), "A ship was refused.");
            Assert.That(smites.TryShake(grid, out _), Is.False, "A second smite stacked on the first.");
        });

        // Part-way into the first pulse: a later one may bring the item back.
        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Vector2.Distance(Position(item), middle), Is.GreaterThan(0.5f), "The loose item wasn't thrown.");
            Assert.That(Vector2.Distance(Position(chair), anchoredAt), Is.LessThan(0.01f), "The anchored chair moved.");
            Assert.That(Vector2.Distance(Position(seat), seatAt), Is.LessThan(0.5f), "A seat with someone buckled in was thrown.");
            Assert.That(entMan.GetComponent<TransformComponent>(person).ParentUid, Is.EqualTo(seat), "The person left the seat.");
        });

        await pair.RunSeconds(7f);
        await server.WaitAssertion(() =>
            Assert.That(entMan.HasComponent<WGShipSmiteComponent>(grid), Is.False, "The smite never ended."));

        await pair.CleanReturnAsync();

        Vector2 Position(EntityUid uid) => entMan.GetComponent<TransformComponent>(uid).LocalPosition;
    }

    /// <summary>On a deck shorter than any throw, every direction leads off it, so the item has to stay where it is.</summary>
    [Test]
    public async Task ThrowsNothingOffTheDeck()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var middle = new Vector2(1.5f, 1.5f);
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            LayDeck(pair, grid, 3);
            entMan.EnsureComponent<VesselComponent>(grid).VesselId = "Guppy";
            item = entMan.SpawnAttachedTo("Crowbar", new EntityCoordinates(grid, middle));
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() => Assert.That(server.System<WGShipSmiteSystem>().TryShake(grid, out _), "A ship was refused."));

        // Two pulses.
        await pair.RunSeconds(1.8f);
        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(item);
            Assert.That(xform.GridUid, Is.EqualTo(grid), "The item was thrown off the ship.");
            Assert.That(Vector2.Distance(xform.LocalPosition, middle), Is.LessThan(0.1f), "The item was thrown towards the edge.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A square deck from the grid's origin, with gravity. It has no air, so no wind moves anything either.</summary>
    private static void LayDeck(TestPair pair, EntityUid grid, int size)
    {
        DrydockTest.SetFloor(pair, grid, size);
        var gravity = pair.Server.EntMan.EnsureComponent<GravityComponent>(grid);
        pair.Server.System<GravitySystem>().EnableGravity(grid, gravity);
    }
}
