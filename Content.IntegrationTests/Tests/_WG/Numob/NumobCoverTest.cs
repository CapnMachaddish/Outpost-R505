#nullable enable
using System.Threading;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The cover search picks a tile hidden from the hostile behind the wall between them, and never one that would hurt
/// the mob, though it is the nearest hidden tile.
/// </summary>
[TestFixture]
[TestOf(typeof(MobTacticsSystem))]
public sealed class NumobCoverTest
{
    // The wall that hides the far side of the room from the hostile.
    private const int WallY = 7;
    private const int WallFrom = 4;
    private const int WallTo = 10;

    [Test]
    public async Task CoverIsHiddenAndSafeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mob = default, hostile = default;

        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, 15, 15);
            for (var x = WallFrom; x <= WallTo; x++)
            {
                entMan.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, x, WallY));
            }

            hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 7, 1));
            mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 7, 5));
            Assert.That(entMan.HasComponent<MobCoverComponent>(mob), "Precondition: a mercenary takes cover.");
            Assert.That(entMan.HasComponent<MobHazardComponent>(mob), "Precondition: a mercenary sees hazards.");
        });

        // The pathfinder builds its graph of the room.
        await pair.RunSeconds(1f);

        var open = await Pick(pair, mob, hostile);
        // A negative crossing penalty disables pruning. With no allies the score stays identical.
        var cover = entMan.GetComponent<MobCoverComponent>(mob);
        var originalWeight = cover.PathFireLineWeight;
        await server.WaitPost(() => cover.PathFireLineWeight = -1f);
        var exhaustive = await Pick(pair, mob, hostile);
        await server.WaitAssertion(() =>
        {
            cover.PathFireLineWeight = originalWeight;
            Assert.That(Tile(entMan, open), Is.EqualTo(Tile(entMan, exhaustive)));
            AssertHidden(pair, mob, hostile, open);
            Assert.That(Tile(entMan, open).Y, Is.EqualTo(WallY + 1), "the nearest hidden tiles, right behind the wall, were not picked");

            // Every tile right behind the wall now hurts.
            for (var x = WallFrom; x <= WallTo; x++)
            {
                entMan.SpawnAttachedTo(NumobTestKit.Hazard, NumobTestKit.Tile(map, x, WallY + 1));
            }
        });

        await pair.RunSeconds(0.5f);
        var safe = await Pick(pair, mob, hostile);
        await server.WaitAssertion(() =>
        {
            AssertHidden(pair, mob, hostile, safe);
            Assert.That(entMan.System<MobHazardSystem>().IsHazard(mob, safe), Is.False, "the cover picked is a hazard");
            Assert.That(Tile(entMan, safe).Y, Is.GreaterThan(WallY + 1), "the cover picked is behind the wall on a hazard");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Runs a fall back pick, which awaits paths, ticking the server until it finishes.</summary>
    private static async Task<EntityCoordinates> Pick(TestPair pair, EntityUid mob, EntityUid hostile)
    {
        var server = pair.Server;
        Task<CoverPick?>? task = null;
        await server.WaitPost(() =>
        {
            var blackboard = server.EntMan.GetComponent<HTNComponent>(mob).Blackboard;
            task = server.EntMan.System<MobTacticsSystem>().PickFallBackPoint(mob, hostile, blackboard, CancellationToken.None);
        });

        for (var i = 0; i < 60 && !task!.IsCompleted; i++)
        {
            await server.WaitRunTicks(5);
        }

        Assert.That(task!.IsCompleted, Is.True, "the cover search never finished");
        var pick = await task;
        Assert.That(pick, Is.Not.Null, "the cover search found nothing");
        Assert.That(pick!.Value.Picked, Is.True, "the exposed mob stayed where it was");
        return pick.Value.Target;
    }

    private static void AssertHidden(TestPair pair, EntityUid mob, EntityUid hostile, EntityCoordinates point)
    {
        var entMan = pair.Server.EntMan;
        var xforms = entMan.System<SharedTransformSystem>();
        var senses = entMan.System<MobSensesSystem>();
        Assert.That(senses.CanSee(xforms.GetMapCoordinates(hostile), xforms.GetMapCoordinates(mob)), Is.True,
            "Precondition: the mob stands in the hostile's sight.");
        Assert.That(senses.CanSee(xforms.GetMapCoordinates(hostile), xforms.ToMapCoordinates(point)), Is.False,
            "the cover picked is in the hostile's sight");
    }

    private static Vector2i Tile(IEntityManager entMan, EntityCoordinates point)
    {
        var grid = entMan.System<SharedTransformSystem>().GetGrid(point)!.Value;
        return entMan.System<SharedMapSystem>().CoordinatesToTile(grid, entMan.GetComponent<MapGridComponent>(grid), point);
    }
}
