#nullable enable
using System.Numerics;
using Content.Shared.Teleportation.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A random portal flung anomaly cores off a wreck and left them parented to it, where nothing could reach them.</summary>
[TestFixture]
[TestOf(typeof(SharedPortalSystem))]
public sealed class WGPortalLandingTest
{
    // It throws up to 100 tiles, so what it throws all but surely leaves the test grid's one tile.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestRandomPortal
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      portalFixture:
        shape:
          !type:PhysShapeCircle
          radius: 0.35
        layer:
        - WallLayer
        mask:
        - FullTileMask
        hard: false
  - type: Portal
    maxRandomRadius: 100
";

    [Test]
    public async Task AThingThrownOffItsGridBelongsToTheMap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            var middle = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            entMan.SpawnAttachedTo("WGTestRandomPortal", middle);
            item = entMan.SpawnAttachedTo("CrowbarRed", middle);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var at = transforms.GetMapCoordinates(item);
            Assert.That((at.Position - new Vector2(0.5f, 0.5f)).Length(), Is.GreaterThan(0.1f), "The portal didn't throw it.");

            var under = maps.TryFindGridAt(at, out var grid, out _) ? grid : map.MapUid;
            Assert.That(entMan.GetComponent<TransformComponent>(item).ParentUid, Is.EqualTo(under),
                "It belongs to a grid it isn't on.");
        });

        await pair.CleanReturnAsync();
    }
}
