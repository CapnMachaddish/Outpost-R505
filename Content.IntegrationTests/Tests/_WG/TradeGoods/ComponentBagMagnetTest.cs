#nullable enable
using System.Linq;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>A component bag's magnet passes over parts too big for it and takes the ones that fit (report 2745).</summary>
[TestFixture]
[TestOf(typeof(MagnetPickupSystem))]
public sealed class ComponentBagMagnetTest
{
    [Test]
    public async Task BigPartsDontStopTheMagnet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid bag = default;
        const int each = 5;

        await server.WaitAssertion(() =>
        {
            bag = em.SpawnAttachedTo("WGComponentBag", map.GridCoords);
            for (var i = 0; i < each; i++)
            {
                em.SpawnAttachedTo("ArmorPlateEconomy1", map.GridCoords);
                em.SpawnAttachedTo("MicroprocessorEconomy1", map.GridCoords);
            }

            Assert.That(server.System<ItemToggleSystem>().TryActivate(bag), Is.True, "The magnet didn't turn on.");
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            var held = em.GetComponent<StorageComponent>(bag).Container.ContainedEntities
                .Select(item => em.GetComponent<MetaDataComponent>(item).EntityPrototype!.ID)
                .ToList();
            Assert.That(held, Has.Count.EqualTo(each));
            Assert.That(held, Is.All.EqualTo("MicroprocessorEconomy1"));
        });

        await pair.CleanReturnAsync();
    }
}
