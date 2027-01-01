#nullable enable
using Content.Server._Mono.FireControl;
using Content.Server._WG.CombatConsole;
using Content.Shared._Mono.ShipGuns;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.CombatConsole;

/// <summary>A weapon the gunnery server has no room for says so, and one it has room for doesn't.</summary>
[TestFixture]
public sealed class WGGunLinkExamineTest
{
    [Test]
    public async Task OnlyAWeaponTooBigForTheServerIsRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var examine = server.System<WGGunLinkExamineSystem>();
            var fireControl = server.System<FireControlSystem>();
            var serverUid = em.SpawnAttachedTo(null, map.GridCoords);
            var link = em.AddComponent<FireControlServerComponent>(serverUid);
            link.ConnectedGrid = map.Grid.Owner;
            link.ProcessingPower = 10;
            link.UsedProcessingPower = 3;
            em.EnsureComponent<FireControlGridComponent>(map.Grid.Owner).ControllingServer = serverUid;

            var gun = em.SpawnAttachedTo(null, map.GridCoords);
            var control = em.AddComponent<FireControllableComponent>(gun);
            em.AddComponent(gun, new ShipGunClassComponent { Class = ShipGunClass.Heavy });
            var cost = fireControl.GetProcessingPowerCost(gun, control);
            Assert.That(cost, Is.EqualTo(9));

            Assert.That(examine.Refused((gun, control), cost), Is.Null, "A loose gun never asked for a link.");
            Assert.That(server.System<SharedTransformSystem>().AnchorEntity(gun, em.GetComponent<TransformComponent>(gun)), Is.True);
            Assert.That(examine.Refused((gun, control), cost), Is.EqualTo(7), "The server has seven left and the gun needs nine.");

            link.ProcessingPower = 12;
            Assert.That(examine.Refused((gun, control), cost), Is.Null, "Now it fits.");

            em.DeleteEntity(gun);
            em.DeleteEntity(serverUid);
        });
        await pair.CleanReturnAsync();
    }
}
