using System.Linq;
using System.Numerics;
using Content.Server._WG.Crayons;
using Content.Server.Decals;
using Content.Shared._WG.Crayons;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Crayons;

/// <summary>A crayon draws at the rotation picked in its window, and upright until one is.</summary>
[TestFixture]
[TestOf(typeof(WGCrayonRotationSystem))]
public sealed class CrayonRotationTest
{
    [Test]
    public async Task DrawsAtItsRotation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var crayon = entities.SpawnAttachedTo("CrayonRed", map.GridCoords);
            var spot = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));

            Angle[] Draw()
            {
                var ev = new AfterInteractEvent(user, crayon, null, spot, true);
                entities.EventBus.RaiseLocalEvent(crayon, ev);
                return entities.System<DecalSystem>().GetDecalsInRange(map.Grid, spot.Position)
                    .OrderBy(d => d.Index).Select(d => d.Decal.Angle).ToArray();
            }

            Assert.That(Draw(), Is.EqualTo(new[] { Angle.Zero }), "An unturned crayon draws upright.");

            entities.EventBus.RaiseLocalEvent(crayon, new WGCrayonRotateMessage(Angle.FromDegrees(45)));
            Assert.That(Draw().Last().Degrees, Is.EqualTo(45).Within(0.01), "The drawing wasn't turned.");

            entities.EventBus.RaiseLocalEvent(crayon, new WGCrayonRotateMessage(new Angle(double.NaN)));
            Assert.That(entities.System<WGCrayonRotationSystem>().GetRotation(crayon).Degrees, Is.EqualTo(45).Within(0.01));

            entities.DeleteEntity(user);
            entities.DeleteEntity(crayon);
        });

        await pair.CleanReturnAsync();
    }
}
