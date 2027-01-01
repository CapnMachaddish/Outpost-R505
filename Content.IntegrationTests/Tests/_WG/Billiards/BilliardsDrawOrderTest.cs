using System.Linq;
using System.Numerics;
using Content.Client._WG.Billiards;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._WG.Billiards;

/// <summary>People behind and beside a billiards table are drawn under it; those in front or on it are drawn over it.</summary>
[TestFixture]
public sealed class BilliardsDrawOrderTest
{
    [Test]
    public async Task PeopleBehindTheTableAreDrawnUnderIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var map = await pair.CreateTestMap();
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var order = entMan.System<BilliardsDrawOrderSystem>();
            var sprites = entMan.System<SpriteSystem>();
            var centre = map.CGridCoords.Offset(new Vector2(0.5f, 0.5f));
            var table = entMan.SpawnAttachedTo("WGBilliardsTable", centre);

            EntityUid Stand(float x, float y)
            {
                var person = entMan.SpawnAttachedTo("MobHumanDummy", centre.Offset(new Vector2(x, y)));
                sprites.SetDrawDepth(person, (int) DrawDepth.Mobs);
                return person;
            }

            var north = Stand(0f, 0.95f);
            var west = Stand(-1.85f, 0f);
            var east = Stand(1.85f, 0f);
            var south = Stand(0f, -0.95f);
            var onTop = Stand(0f, 0.2f);
            var away = Stand(0f, 3f);
            var people = new[] { north, west, east, south, onTop, away };

            void Check(string message, params EntityUid[] under)
            {
                foreach (var person in people)
                {
                    var expected = under.Contains(person) ? DrawDepth.Objects : DrawDepth.Mobs;
                    var offset = entMan.GetComponent<TransformComponent>(person).LocalPosition - centre.Position;
                    Assert.That(entMan.GetComponent<SpriteComponent>(person).DrawDepth, Is.EqualTo((int) expected), $"{message}, {offset} from the table.");
                }
            }

            // As a highlight leaves it.
            var highlighted = entMan.GetComponent<SpriteComponent>(north);
            highlighted.RenderOrder = 5;

            var view = Box2.CenteredAround(Vector2.Zero, new Vector2(20f, 20f));
            Assert.Multiple(() =>
            {
                order.Lower(map.MapId, view, Angle.Zero);
                Check("Upright view", north, west, east);
                Assert.That(highlighted.RenderOrder, Is.Zero, "A highlight puts someone back over the table.");

                order.Restore();
                Check("After drawing");
                Assert.That(highlighted.RenderOrder, Is.EqualTo(5));

                // With the view upside down, the south side is the far one.
                order.Lower(map.MapId, view, Angle.FromDegrees(180));
                Check("View upside down", south, west, east);
                order.Restore();

                // Turned an eighth, the table's north and east sides face away.
                order.Lower(map.MapId, view, Angle.FromDegrees(45));
                Check("View at an angle", north, east);
                order.Restore();
            });

            foreach (var person in people)
            {
                entMan.DeleteEntity(person);
            }

            entMan.DeleteEntity(table);
        });

        await pair.CleanReturnAsync();
    }
}
