#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.CCVar;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>Exercises orders, competing claims and civilian jobs.</summary>
[TestFixture]
public sealed class NumobWorkTest
{
    [Test]
    public async Task SameOrderResumesAndMoveWakes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var mob = em.SpawnAttachedTo("MobCow", map.GridCoords);
            em.EnsureComponent<NumobComponent>(mob);
            var commands = em.System<MobCommandSystem>();
            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "player", priority: MobCommand.Encounter)));
            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "ship", priority: MobCommand.Surrender)));
            commands.Clear(mob, "ship");
            Assert.That(commands.TryGetCommand(mob, out var kind, out var issuer));
            Assert.That(kind, Is.EqualTo(MobCommandKind.StandDown));
            Assert.That(issuer, Is.EqualTo("player"));
            commands.Clear(mob);
            var htn = em.GetComponent<HTNComponent>(mob);
            var npc = em.System<NPCSystem>();
            npc.SleepNPC(mob, htn);
            Assert.That(commands.Command(mob, MobCommand.MoveTo(NumobTestKit.Tile(map, 4, 0))));
            Assert.That(npc.IsAwake(mob, htn));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LosingPlanStopsAtClaim()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var first = em.SpawnAttachedTo("MobCow", map.GridCoords);
            var second = em.SpawnAttachedTo("MobCow", map.GridCoords);
            var seat = em.SpawnAttachedTo("Chair", map.GridCoords);
            var a = em.GetComponent<HTNComponent>(first).Blackboard;
            var b = em.GetComponent<HTNComponent>(second).Blackboard;
            var claim = new MobClaimOperator();
            IoCManager.InjectDependencies(claim);
            claim.Initialize(em.EntitySysManager);
            a.SetValue(claim.Key, seat);
            b.SetValue(claim.Key, seat);
            Assert.That(claim.Plan(a, default).GetAwaiter().GetResult().Valid);
            Assert.That(claim.Plan(b, default).GetAwaiter().GetResult().Valid);
            claim.Startup(a);
            claim.Startup(b);
            Assert.That(claim.Update(a, 0), Is.EqualTo(HTNOperatorStatus.Finished));
            Assert.That(claim.Update(b, 0), Is.EqualTo(HTNOperatorStatus.Failed));
            claim.PlanShutdown(b);
            var errands = em.System<MobErrandSystem>();
            Assert.That(errands.Claimant(seat), Is.EqualTo(first));
            claim.PlanShutdown(a);
            Assert.That(errands.TryClaim(second, seat));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CivilianCompletesVisit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var timing = server.ResolveDependency<IGameTiming>();
        var walked = new List<string>();
        await NumobTestKit.StayAwake(pair, async () =>
        {
            EntityUid desk = default, clerk = default;
            await server.WaitPost(() =>
            {
                // A visit that fails is tried again 10 to 60 s later, so how it ends doesn't show why; the trace does.
                server.CfgMan.SetCVar(NumobCVars.NumobTrace, true);
                NumobTestKit.Floor(pair, map, 8, 5, gravity: true);
                desk = em.SpawnAttachedTo("WGCivilianDesk", NumobTestKit.Tile(map, 5, 2));
                em.GetComponent<MobWorkPostComponent>(desk).Duration = TimeSpan.FromSeconds(1);
            });
            // Let pathfinding register the desk as well as the floor before the clerk's first round.
            await server.WaitRunTicks(90);
            await server.WaitAssertion(() =>
            {
                NumobTestKit.FillAir(pair, map);
                clerk = em.SpawnAttachedTo("WGMobCivilian", NumobTestKit.Tile(map, 1, 2));
                Assert.That(em.GetComponent<NumobComponent>(clerk).ActiveRoot?.Id, Is.EqualTo("WGCivilianCompound"));
            });
            // Path requests share a time budget with the other tests' servers, so the walk is waited out, not timed.
            for (var second = 0; second < 30 && em.GetComponent<MobWorkPostComponent>(desk).Completed == 0; second++)
            {
                await server.WaitRunTicks(timing.TickRate);
                await server.WaitPost(() => walked.Add($"{em.GetComponent<TransformComponent>(clerk).LocalPosition:0.0}"
                    + (em.GetComponent<MobWorkerComponent>(clerk).Post == desk ? " sent" : "")
                    + (em.System<MobJobSystem>().Avoids(clerk, desk) ? " given up" : "")));
            }

            await server.WaitRunTicks(timing.TickRate);
            await server.WaitAssertion(() =>
            {
                server.CfgMan.SetCVar(NumobCVars.NumobTrace, false);
                Assert.That(em.GetComponent<MobWorkPostComponent>(desk).Due, Is.GreaterThan(timing.CurTime),
                    $"No visit in {walked.Count} s. Each second, where the clerk was and whether he was sent to the desk: "
                    + $"{string.Join("; ", walked)}. {em.System<NumobDebugSystem>().Describe((clerk, em.GetComponent<NumobComponent>(clerk)))}");
                Assert.That(em.System<MobErrandSystem>().Claimant(desk), Is.Null);
                var post = em.GetComponent<MobWorkPostComponent>(desk);
                Assert.That(post.Completed, Is.GreaterThanOrEqualTo(1), "The finished visit was not counted.");
                Assert.That(post.LastWorker, Is.EqualTo(clerk));
                var papers = em.System<EntityLookupSystem>().GetEntitiesInRange(em.GetComponent<TransformComponent>(desk).Coordinates, 0.75f)
                    .Count(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "Paper");
                Assert.That(papers, Is.GreaterThanOrEqualTo(1), "The desk made no paper for the finished visit.");
            });
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task WorkersSharePostsAndRespectSkills(bool frightened)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid first = default, second = default, desk = default, locked = default;
        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 8, 3, gravity: true);
                desk = em.SpawnAttachedTo("WGCivilianDesk", NumobTestKit.Tile(map, 6, 1));
                locked = em.SpawnAttachedTo("WGCivilianDesk", NumobTestKit.Tile(map, 3, 1));
                em.GetComponent<MobWorkPostComponent>(locked).Skill = "Engineer";
                first = NumobTestKit.Mob(em, "WGMobCivilian", NumobTestKit.Tile(map, 0, 0), true);
                second = NumobTestKit.Mob(em, "WGMobCivilian", NumobTestKit.Tile(map, 0, 2), true);
            });
            var tickRate = server.ResolveDependency<IGameTiming>().TickRate;
            await server.WaitRunTicks(3 * tickRate);
            EntityUid waiting = default;
            await server.WaitAssertion(() =>
            {
                var errands = em.System<MobErrandSystem>();
                Assert.That(errands.Claimant(locked), Is.Null);
                var assigned = errands.Claimant(desk);
                Assert.That(assigned, Is.EqualTo(first).Or.EqualTo(second));
                var worker = assigned!.Value;
                waiting = worker == first ? second : first;
                Assert.That(em.GetComponent<MobWorkerComponent>(waiting).Post, Is.Null);
                var step = new MobJobStepOperator { InPlace = true };
                IoCManager.InjectDependencies(step);
                step.Initialize(em.EntitySysManager);
                var board = em.GetComponent<HTNComponent>(worker).Blackboard;
                Assert.That(step.Plan(board, default).GetAwaiter().GetResult().Valid, Is.False);
                Assert.That(em.System<MobJobSystem>().TryGetActiveJob(worker, out var job, out var stage));
                Assert.That(job.JobName, Is.EqualTo("Rounds"));
                Assert.That(job.Act(worker, stage), Is.EqualTo(HTNOperatorStatus.Failed));
                if (frightened)
                {
                    var threat = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 1, 1));
                    var at = em.System<SharedTransformSystem>().GetMapCoordinates(threat);
                    var wary = em.GetComponent<MobWaryComponent>(worker);
                    em.System<MobWarySystem>().Startle((worker, wary), threat, at, true, false);
                    Assert.That(wary.State, Is.EqualTo(MobWaryState.Flee));
                    Assert.That(em.GetComponent<MobWaryComponent>(waiting).State, Is.EqualTo(MobWaryState.Calm));
                }
                else
                {
                    em.RemoveComponent<MobWorkerComponent>(worker);
                    Assert.That(errands.Claimant(desk), Is.Null);
                }
            });
            await server.WaitRunTicks(3 * tickRate);
            await server.WaitAssertion(() =>
                Assert.That(em.System<MobErrandSystem>().Claimant(desk), Is.EqualTo(waiting)));
        });
        await pair.CleanReturnAsync();
    }
}
