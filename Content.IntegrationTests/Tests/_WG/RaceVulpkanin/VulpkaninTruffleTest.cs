#nullable enable
using System.Linq;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Parallax;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.RaceVulpkanin.VulpkaninCacheTest;

namespace Content.IntegrationTests.Tests._WG.RaceVulpkanin;

/// <summary>A find lies a short walk away, comes up where the nose put it, and the next one takes its time.</summary>
[TestFixture]
[TestOf(typeof(WGTruffleSystem))]
public sealed class VulpkaninTruffleTest
{
    private const string Nose = "WGTestTruffleNose";
    private static readonly Vector2i Start = new(4, 4);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestTruffleNose
  parent: MobVulpkanin
  components:
  - type: WGTruffleNose
    firstFind: 0
    digDelay: 1
";

    [Test]
    public async Task FindIsDugUpAndTheNextWaits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SetupGround(pair, lasts: true);
        var truffles = server.System<WGTruffleSystem>();
        EntityUid vulp = default;
        var spot = Vector2i.Zero;

        await server.WaitPost(() =>
        {
            var ground = (map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map));
            for (var x = -16; x <= 16; x += 8)
            for (var y = -16; y <= 16; y += 8)
            {
                server.System<BiomeSystem>().WgLoadChunk(ground, new Vector2i(x, y));
            }

            vulp = entMan.SpawnAttachedTo(Nose, At(map, Start));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var nose = entMan.GetComponent<WGTruffleNoseComponent>(vulp);
            Assert.That(truffles.TryFind((vulp, nose)), Is.True);
            Assert.That(nose.Ground, Is.EqualTo(map));
            spot = nose.Tile;
            Assert.That((spot - Start).Length, Is.InRange(5f, 15.5f));
            entMan.System<SharedTransformSystem>().SetCoordinates(vulp, At(map, spot));
        });
        await pair.RunTicksSync(5);
        await Dig(pair, vulp);

        await server.WaitAssertion(() =>
        {
            var nose = entMan.GetComponent<WGTruffleNoseComponent>(vulp);
            var kinds = server.ResolveDependency<IPrototypeManager>().Index(nose.Finds).Weights.Keys;
            var found = entMan.System<EntityLookupSystem>().GetEntitiesInRange(At(map, spot), 1f, LookupFlags.Uncontained)
                .Count(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype is { } proto && kinds.Contains(proto.ID));
            Assert.Multiple(() =>
            {
                Assert.That(found, Is.GreaterThan(0), "Nothing came up.");
                Assert.That(nose.Ground, Is.Null);
                Assert.That(truffles.TryFind((vulp, nose)), Is.False, "The next find didn't wait.");
                Assert.That(entMan.Count<WGPawHoleComponent>(), Is.Zero, "Digging for a truffle made a hole.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
