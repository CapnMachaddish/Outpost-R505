#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server.NPC.HTN;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>A mob standing on a hazard knows it is in one, plans its escape and walks off it.</summary>
[TestFixture]
[TestOf(typeof(MobHazardSystem))]
public sealed class NumobHazardTest
{
    [Test]
    public async Task MobEscapesHazardTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() =>
            {
                NumobTestKit.Floor(pair, map, 9, 9, gravity: true);
                entMan.SpawnAttachedTo(NumobTestKit.Hazard, NumobTestKit.Tile(map, 4, 4));
            });

            // The pathfinder builds its graph of the room.
            await pair.RunSeconds(1f);
            await server.WaitAssertion(() =>
            {
                NumobTestKit.FillAir(pair, map);
                mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 4, 4), awake: true);
                Assert.That(entMan.System<MobHazardSystem>().InHazard(mob), Is.True, "the mob doesn't know it stands on a hazard");
                var htn = entMan.GetComponent<HTNComponent>(mob);
                var inHazard = new MobInHazardPrecondition();
                inHazard.Initialize(entMan.EntitySysManager);
                Assert.That(inHazard.IsMet(htn.Blackboard), Is.True, "the hazard branch is closed to a mob on a hazard");
                htn.Enabled = true;
            });

            var escaped = false;
            for (var i = 0; i < 30 && !escaped; i++)
            {
                await pair.RunSeconds(0.2f);
                await server.WaitPost(() => escaped = !entMan.System<MobHazardSystem>().InHazard(mob));
            }

            await server.WaitAssertion(() =>
            {
                var counts = entMan.GetComponent<NumobComponent>(mob).Counts;
                Assert.That(counts.GetValueOrDefault(nameof(MobDecisionKind.Escape)), Is.GreaterThan(0), "the mob never planned an escape");
                var htn = entMan.GetComponent<HTNComponent>(mob);
                Assert.That(escaped, Is.True, $"the mob is still on the hazard: pos={entMan.GetComponent<TransformComponent>(mob).LocalPosition} "
                    + $"plan={string.Join(",", htn.Plan?.BranchTraversalRecord ?? new())} op={htn.Plan?.CurrentOperator.GetType().Name} "
                    + $"counts={string.Join(" ", counts.Select(c => $"{c.Key}={c.Value}"))}");
                entMan.GetComponent<HTNComponent>(mob).Enabled = false;
            });
        });

        await pair.CleanReturnAsync();
    }
}
