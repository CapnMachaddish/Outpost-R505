#nullable enable
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Clothing;

/// <summary>A balaclava covers the mouth from its own slot, so with sunglasses it hides who is wearing it.</summary>
[TestFixture]
public sealed class BalaclavaIdentityTest
{
    [Test]
    public async Task HidesAFaceWithEyewear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var balaclava = entMan.SpawnAttachedTo("ClothingBalaclavaSkiMaskBlack", map.GridCoords);
            var glasses = entMan.SpawnAttachedTo("ClothingEyesGlassesSunglasses", map.GridCoords);

            Assert.That(inventory.TryEquip(mob, balaclava, "balaclava", silent: true, force: true));
            Assert.That(Coverage(), Is.EqualTo(IdentityBlockerCoverage.MOUTH), "The balaclava's slot is not asked.");

            Assert.That(inventory.TryEquip(mob, glasses, "eyes", silent: true, force: true));
            Assert.That(Coverage(), Is.EqualTo(IdentityBlockerCoverage.FULL), "Balaclava and sunglasses show the face.");

            IdentityBlockerCoverage Coverage()
            {
                var ev = new SeeIdentityAttemptEvent();
                entMan.EventBus.RaiseLocalEvent(mob, ev);
                return ev.TotalCoverage;
            }
        });

        await pair.CleanReturnAsync();
    }
}
