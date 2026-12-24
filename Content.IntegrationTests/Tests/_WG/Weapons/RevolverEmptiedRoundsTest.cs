#nullable enable
using System.Linq;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>Live rounds tipped out of a revolver stay; only spent casings are cleaned up (report 2662).</summary>
[TestFixture]
[TestOf(typeof(SharedGunSystem))]
public sealed class RevolverEmptiedRoundsTest
{
    [Test]
    public async Task LiveRoundsDontDespawn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var guns = entMan.System<SharedGunSystem>();

        await server.WaitAssertion(() =>
        {
            var revolver = entMan.SpawnAttachedTo("WeaponRevolverMateba", map.GridCoords);
            var comp = entMan.GetComponent<RevolverAmmoProviderComponent>(revolver);

            // One chamber was fired: its casing is the only thing that may go.
            comp.Chambers[0] = false;
            guns.EmptyRevolver(revolver, comp);

            var rounds = entMan.AllEntities<CartridgeAmmoComponent>().ToList();
            Assert.That(rounds, Has.Count.EqualTo(comp.Capacity), "The cylinder didn't empty onto the floor.");
            Assert.Multiple(() =>
            {
                Assert.That(rounds.Count(round => round.Comp.Spent), Is.EqualTo(1));
                foreach (var round in rounds)
                {
                    Assert.That(entMan.HasComponent<TimedDespawnComponent>(round), Is.EqualTo(round.Comp.Spent),
                        $"{entMan.ToPrettyString(round)}, spent: {round.Comp.Spent}");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}