#nullable enable
using System.Numerics;
using Content.Server._WG.Numob;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// A mob's memory of a hostile on its ship moves and turns with the ship: the remembered point stays on the same spot
/// of the deck, and a remembered heading or velocity turns with the hull.
/// </summary>
[TestFixture]
[TestOf(typeof(NumobSystem))]
public sealed class NumobAnchorTest
{
    [Test]
    public async Task MemoryMovesWithTheShipTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var ai = entMan.System<NumobSystem>();
            var senses = entMan.System<MobSensesSystem>();
            var xforms = entMan.System<SharedTransformSystem>();
            var grid = map.Grid.Owner;
            NumobTestKit.Floor(pair, map, 10, 10);

            var mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1));
            var hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 6));
            var comp = entMan.GetComponent<MobSensesComponent>(mob);
            senses.RecordThreat((mob, comp), hostile);
            var entry = comp.Known.Find(known => known.Uid == hostile);
            Assert.That(entry, Is.Not.Null, "the attacker is not remembered");
            Assert.That(entry!.Position.EntityId, Is.EqualTo(grid), "the remembered point is not kept on the ship");

            // Heading and velocity as a sense pass keeps them, in the frame of the remembered point.
            comp.LostPosition = entry.Position;
            comp.LostHeading = ai.AnchorDirection(comp.LostPosition, Vector2.UnitX);
            entry.Velocity = ai.AnchorDirection(entry.Position, new Vector2(0f, -2f));
            var deck = new Vector2(6.5f, 6.5f);
            var before = ai.ToMap(entry.Position).Position;
            entMan.DeleteEntity(hostile);

            var turn = Angle.FromDegrees(90);
            xforms.SetWorldPosition(grid, new Vector2(40f, -25f));
            xforms.SetWorldRotation(grid, turn);
            var expected = Vector2.Transform(deck, xforms.GetWorldMatrix(grid));

            var after = ai.ToMap(entry.Position);
            Assert.That(after.MapId, Is.EqualTo(map.MapId));
            Assert.That((after.Position - expected).Length(), Is.LessThan(0.01f), "the remembered point did not move with the ship");
            Assert.That((after.Position - before).Length(), Is.GreaterThan(10f), "Precondition: the ship moved.");
            Assert.That((ai.ToMap(comp.ThreatPosition).Position - expected).Length(), Is.LessThan(0.01f),
                "the attacker's remembered spot did not move with the ship");
            Assert.That((ai.ToMap(comp.LostPosition).Position - expected).Length(), Is.LessThan(0.01f));

            var heading = ai.ToWorldDirection(comp.LostPosition, comp.LostHeading);
            Assert.That((heading - turn.RotateVec(Vector2.UnitX)).Length(), Is.LessThan(0.01f), "the lost heading did not turn with the ship");
            var velocity = ai.ToWorldDirection(entry.Position, entry.Velocity);
            Assert.That((velocity - turn.RotateVec(new Vector2(0f, -2f))).Length(), Is.LessThan(0.01f),
                "the remembered velocity did not turn with the ship");
        });

        await pair.CleanReturnAsync();
    }
}
