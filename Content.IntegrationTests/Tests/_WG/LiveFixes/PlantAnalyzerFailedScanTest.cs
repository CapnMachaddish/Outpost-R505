#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Hands.Systems;
using Content.Shared._Mono.PlantAnalyzer;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A scan that can't start leaves the plant analyzer ready for the next one.</summary>
[TestFixture]
public sealed class PlantAnalyzerFailedScanTest
{
    [Test]
    public async Task FailedStartDoesNotStickTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var analyzer = entMan.SpawnAttachedTo("PlantAnalyzer", map.GridCoords);
            var seeds = entMan.SpawnAttachedTo("WheatSeeds", map.GridCoords.Offset(new Vector2(20f, 0f)));
            Assert.That(server.System<HandsSystem>().TryPickupAnyHand(user, analyzer), Is.True, "The analyzer wasn't picked up.");
            var component = entMan.GetComponent<PlantAnalyzerComponent>(analyzer);

            // Out of reach, whatever the click claimed, so the do-after is refused as it starts.
            Click(user, analyzer, seeds);
            Assert.That(component.DoAfter, Is.Null, "A scan that never started still counts as running.");

            server.System<SharedTransformSystem>().SetCoordinates(seeds, map.GridCoords);
            Click(user, analyzer, seeds);
            Assert.That(component.DoAfter, Is.Not.Null, "The next scan didn't start.");
        });

        await pair.CleanReturnAsync();

        void Click(EntityUid user, EntityUid analyzer, EntityUid target)
        {
            var coords = entMan.GetComponent<TransformComponent>(target).Coordinates;
            entMan.EventBus.RaiseLocalEvent(analyzer, new AfterInteractEvent(user, analyzer, target, coords, true));
        }
    }
}
