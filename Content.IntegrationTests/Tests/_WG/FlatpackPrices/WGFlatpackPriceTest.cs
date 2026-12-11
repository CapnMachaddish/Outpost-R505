using System.Collections.Generic;
using Content.Server.Cargo.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.FlatpackPrices;

/// <summary>A turret is worth the same packed in its flatpack as built.</summary>
[TestFixture]
public sealed class WGFlatpackPriceTest
{
    [Test]
    public async Task TurretFlatpacksPriceAsTheirTurret()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var entMan = server.EntMan;
        var factory = entMan.ComponentFactory;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var pricing = entMan.System<PricingSystem>();
            var checkedPacks = new List<string>();

            foreach (var proto in protoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract
                    || !proto.TryGetComponent<FlatpackComponent>(out var flatpack, factory)
                    || flatpack.Entity is not { } built
                    || !protoMan.TryIndex(built, out var turret)
                    || !turret.HasComp<GunComponent>(factory)
                    || !turret.TryGetComponent<StaticPriceComponent>(out var turretPrice, factory))
                    continue;

                checkedPacks.Add(proto.ID);
                Assert.That(pricing.GetEstimatedPrice(proto), Is.EqualTo(turretPrice.Price),
                    $"{proto.ID} isn't priced as {built}, the turret it unpacks into.");
            }

            Assert.That(checkedPacks, Is.Not.Empty, "No turret flatpack was found to check.");

            // A real one too, as cargo sells them, not their prototype.
            var pack = entMan.SpawnEntity(checkedPacks[0], map.GridCoords);
            var builtId = entMan.GetComponent<FlatpackComponent>(pack).Entity!.Value;
            var expected = protoMan.Index(builtId).TryGetComponent<StaticPriceComponent>(out var price, factory) ? price.Price : 0;
            Assert.That(pricing.GetPrice(pack), Is.EqualTo(expected), $"A spawned {checkedPacks[0]} sells for less than its turret.");
        });

        await pair.CleanReturnAsync();
    }
}
