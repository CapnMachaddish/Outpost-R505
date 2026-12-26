using System.Collections.Generic;
using System.Linq;
using Content.Server._Starlight.Shadekin;
using Content.Server._WG.Performance;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The filed lights are the switched-on lights in range, however lately they were lit, moved or put away.</summary>
[TestFixture]
[TestOf(typeof(WGLightIndexSystem))]
public sealed class WGLightIndexTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGLightIndexLamp
  components:
  - type: PointLight
    radius: 5

- type: entity
  id: WGLightIndexFloodlight
  components:
  - type: PointLight
    radius: 15
";

    [Test]
    public async Task FiledLightsAreTheLitOnesInRange()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var index = server.System<WGLightIndexSystem>();
        var lights = server.System<PointLightSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var containers = server.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        EntityUid near = default, dark = default, far = default;

        EntityUid Spawn(float x) => entMan.SpawnAttachedTo("WGLightIndexLamp", new EntityCoordinates(grid, x, 0.5f));

        List<EntityUid> Found()
        {
            var found = new List<Entity<PointLightComponent>>();
            index.GetLights(xforms.ToMapCoordinates(new EntityCoordinates(grid, 0.5f, 0.5f)), 10f, found);
            return found.Select(light => light.Owner).ToList();
        }

        await server.WaitAssertion(() =>
        {
            for (var x = 0; x < 30; x++)
            {
                server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid, new Vector2i(x, 0), map.Tile.Tile);
            }

            // The first search files; what is spawned and switched after it has to be seen all the same.
            Assert.That(Found(), Is.Empty);
            near = Spawn(3.5f);
            dark = Spawn(4.5f);
            far = Spawn(25.5f);
            lights.SetEnabled(dark, false);
            Assert.That(Found(), Is.EquivalentTo(new[] { near }), "A lamp just spawned isn't found.");
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(Found(), Is.EquivalentTo(new[] { near }));
            lights.SetEnabled(dark, true);
            Assert.That(Found(), Is.EquivalentTo(new[] { near, dark }), "A lamp just lit isn't found.");
            lights.SetEnabled(near, false);
            Assert.That(Found(), Is.EquivalentTo(new[] { dark }), "A lamp just put out is found.");
            lights.SetEnabled(near, true);
            Assert.That(Found(), Is.EquivalentTo(new[] { near, dark }), "A lamp put out and lit again is missing or listed twice.");
            xforms.SetCoordinates(far, new EntityCoordinates(grid, 8.5f, 0.5f));
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(Found(), Is.EquivalentTo(new[] { near, dark, far }), "A lamp carried into range is never found.");
            var box = entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, 2.5f, 0.5f));
            Assert.That(containers.Insert(near, containers.EnsureContainer<Container>(box, "test")));
            Assert.That(Found(), Does.Contain(near), "A lamp someone holds isn't found.");
            entMan.DeleteEntity(dark);
            Assert.That(Found(), Does.Not.Contain(dark));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wide lamp in the corner of the square searched is found and lights a body there, as with a lookup.</summary>
    [Test]
    public async Task WideLampOnTheDiagonalCounts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var index = server.System<WGLightIndexSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        EntityUid lamp = default, beyond = default, mob = default;

        await server.WaitPost(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            lamp = entMan.SpawnAttachedTo("WGLightIndexFloodlight", new EntityCoordinates(grid, 9.5f, 9.5f));
            beyond = entMan.SpawnAttachedTo("WGLightIndexFloodlight", new EntityCoordinates(grid, 12.5f, 0.5f));
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            var found = new List<Entity<PointLightComponent>>();
            index.GetLights(server.System<SharedTransformSystem>().GetMapCoordinates(mob), 10f, found);
            Assert.That(found.Select(light => light.Owner), Does.Contain(lamp));
            Assert.That(found.Select(light => light.Owner), Does.Not.Contain(beyond));
            Assert.That(server.System<ShadekinSystem>().GetLightExposure(mob), Is.GreaterThan(0f), "The lamp's light doesn't count.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With the filing off no light is held on to; turned on again it finds those lit meanwhile.</summary>
    [Test]
    public async Task NothingIsKeptWhileTurnedOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var index = server.System<WGLightIndexSystem>();
        var map = await pair.CreateTestMap();
        EntityUid lamp = default;

        await server.WaitAssertion(() =>
        {
            entMan.SpawnAttachedTo("WGLightIndexLamp", map.GridCoords);
            Assert.That(index.ListedCount, Is.GreaterThan(0));
            server.CfgMan.SetCVar(WGLightIndexCVars.MaxAge, 0f);
            lamp = entMan.SpawnAttachedTo("WGLightIndexLamp", map.GridCoords);
            Assert.That(index.ListedCount, Is.Zero, "Lights are held with nobody to drop the deleted ones.");
            server.CfgMan.SetCVar(WGLightIndexCVars.MaxAge, WGLightIndexCVars.MaxAge.DefaultValue);
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            var found = new List<Entity<PointLightComponent>>();
            index.GetLights(server.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords), 10f, found);
            Assert.That(found.Select(light => light.Owner), Does.Contain(lamp), "A lamp lit while the filing was off is never found.");
        });

        await pair.CleanReturnAsync();
    }
}
