#nullable enable
using Content.Server.Spawners.Components;
using Content.Shared.Construction.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Prototypes;

/// <summary>The tier 4 salvage parts spawner hands out bluespace stock parts and no lower tier.</summary>
[TestFixture]
public sealed class WGSalvagePartsTierTest
{
    [Test]
    public async Task TopTierSpawnerGivesOnlyTopTierParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var marker = server.ProtoMan.Index<EntityPrototype>("SalvagePartsT4Spawner");
            Assert.That(marker.TryComp<RandomSpawnerComponent>(out var spawner, factory), Is.True);

            var parts = 0;
            foreach (var id in spawner!.Prototypes)
            {
                if (!server.ProtoMan.Index(id).TryComp<MachinePartComponent>(out var part, factory))
                    continue;

                parts++;
                Assert.That(part.Rating, Is.EqualTo(6), $"{id} is below the top tier.");
            }

            Assert.That(parts, Is.EqualTo(3), "It should hold a capacitor, a manipulator and a matter bin.");
        });

        await pair.CleanReturnAsync();
    }
}
