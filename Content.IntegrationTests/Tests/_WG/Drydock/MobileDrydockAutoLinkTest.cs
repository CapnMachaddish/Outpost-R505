#nullable enable
using System.Numerics;
using Content.Server._WG.Drydock;
using Content.Shared._WG.Drydock;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>A mobile crane and console link by themselves when there is only one sensible link to make.</summary>
[TestFixture]
[TestOf(typeof(WGDrydockAutoLinkSystem))]
public sealed class MobileDrydockAutoLinkTest
{
    [Test]
    public async Task APairLinksItselfAndASecondCraneWaitsForAMultitool()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ship = default, crane = default, console = default, second = default;

        await server.WaitPost(() =>
        {
            ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(-300f, 0f));
            DrydockTest.SetFloor(pair, ship, 8);
            crane = DrydockTest.SpawnAnchored(pair, ship, "WGMobileDrydockCrane", new Vector2i(0, 5));
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() =>
        {
            Assert.That(em.GetComponent<WGDrydockCraneComponent>(crane).LinkedConsole, Is.Null, "There is no console yet.");
            console = DrydockTest.SpawnAnchored(pair, ship, "WGComputerMobileDrydock", new Vector2i(5, 0));
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() =>
        {
            Assert.That(em.GetComponent<WGDrydockCraneComponent>(crane).LinkedConsole, Is.EqualTo(console), "Bolting the console down links the pair.");
            second = DrydockTest.SpawnAnchored(pair, ship, "WGMobileDrydockCrane", new Vector2i(3, 5));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGDrydockCraneComponent>(second).LinkedConsole, Is.Null, "The console has its crane already.");
            Assert.That(em.GetComponent<WGDrydockCraneComponent>(crane).LinkedConsole, Is.EqualTo(console));
            DrydockTest.LinkCrane(pair, console, second);
            Assert.That(em.GetComponent<WGDrydockCraneComponent>(second).LinkedConsole, Is.EqualTo(console), "A hand link still works.");
        });
        await pair.CleanReturnAsync();
    }
}
