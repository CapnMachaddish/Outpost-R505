using Content.Server._WG.PortableUplinks;
using Content.Server.Store.Systems;
using Content.Shared.Store.Components;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.PortableUplinks;

/// <summary>A faction's portable uplink opens and takes currency only on a grid with that faction's requisition station.</summary>
[TestFixture]
[TestOf(typeof(WGPortableUplinkSystem))]
public sealed class PortableUplinkTest
{
    [TestCase("BaseSecurityUplinkRadioOfficer", "VendingMachineTSFMCUplink", "VendingMachinePDVUplink")]
    [TestCase("BasePirateUplinkPirateCrew", "VendingMachinePDVUplink", "VendingMachineTSFMCUplink")]
    public async Task OnlyWorksBesideItsOwnStation(string uplinkId, string ownStation, string otherStation)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var uplink = entities.SpawnAttachedTo(uplinkId, map.GridCoords);
            bool Opens()
            {
                var ev = new ActivatableUIOpenAttemptEvent(user);
                entities.EventBus.RaiseLocalEvent(uplink, ev);
                return !ev.Cancelled;
            }

            bool TakesCurrency()
            {
                var ev = new CurrencyInsertAttemptEvent(user, uplink, user, entities.GetComponent<StoreComponent>(uplink));
                entities.EventBus.RaiseLocalEvent(uplink, ev);
                return !ev.Cancelled;
            }

            Assert.That(Opens(), Is.False, "It opens with no station on the grid.");
            Assert.That(TakesCurrency(), Is.False);

            var other = entities.SpawnAttachedTo(otherStation, map.GridCoords);
            Assert.That(Opens(), Is.False, "It opens beside another faction's station.");

            var own = entities.SpawnAttachedTo(ownStation, map.GridCoords);
            Assert.That(Opens(), "It stays shut beside its own station.");
            Assert.That(TakesCurrency());

            // Carried off the grid.
            entities.System<SharedTransformSystem>().SetCoordinates(uplink, new(map.MapUid, 500f, 500f));
            Assert.That(Opens(), Is.False, "It still opens off the grid.");

            foreach (var uid in new[] { user, uplink, other, own })
                entities.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }
}
