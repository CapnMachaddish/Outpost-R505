using Content.Server._NF.Shipyard.Systems;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Maps;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Community;

/// <summary>Checks that the USSP voucher offers the updated Natisk without removing the classic grid.</summary>
[TestFixture]
public sealed class NatiskVoucherTest
{
    [Test]
    public async Task UsspVoucherOffersUpdatedNatisk()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var resources = server.ResolveDependency<IResourceManager>();
            var voucher = entities.SpawnAttachedTo("ShipVoucherUSSPT0", map.GridCoords);
            var console = entities.SpawnAttachedTo("ComputerShipyardUSSP", map.GridCoords);
            var card = entities.SpawnAttachedTo("USSPRiflemanIDCard", map.GridCoords);
            var shipyard = server.System<ShipyardSystem>();
            var vessel = prototypes.Index<VesselPrototype>("WGNatisk");
            var gameMap = prototypes.Index<GameMapPrototype>("WGNatisk");
            var classic = prototypes.Index<VesselPrototype>("Natisk");

            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<AccessComponent>(card).Tags,
                    Does.Contain(new ProtoId<AccessLevelPrototype>("USSP")));
                Assert.That(shipyard.GetAvailableShuttles(console, ShipyardConsoleUiKey.Ussp, targetId: voucher).available,
                    Does.Contain("WGNatisk"));
                Assert.That(shipyard.GetAvailableShuttles(console, ShipyardConsoleUiKey.Ussp, targetId: voucher).available,
                    Does.Not.Contain("Natisk"));
                Assert.That(shipyard.GetAvailableShuttles(console, ShipyardConsoleUiKey.Ussp, targetId: card).available,
                    Does.Not.Contain("WGNatisk"));
                Assert.That(vessel.Purchasable, Is.False);
                Assert.That(vessel.ShuttlePath.ToString(), Is.EqualTo("/SharedMaps/_WG/Community/natisk.yml"));
                Assert.That(gameMap.MapPath, Is.EqualTo(vessel.ShuttlePath));
                Assert.That(gameMap.IsGrid, Is.True);
                Assert.That(gameMap.Stations.ContainsKey("WGNatisk"), Is.True);
                Assert.That(resources.ContentFileExists(vessel.ShuttlePath), Is.True);
                Assert.That(resources.ContentFileExists(classic.ShuttlePath), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }
}
