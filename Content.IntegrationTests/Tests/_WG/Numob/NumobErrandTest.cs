#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// A find whose whitelist names several components finds a thing with any of them, and only a plan that failed sets
/// its thing aside: one cut off by a fight or a command leaves it free.
/// </summary>
[TestFixture]
[TestOf(typeof(MobFindEntityOperator))]
public sealed class NumobErrandTest
{
    /// <summary>A medic can free both hands for its own defibrillator and recover its equipment after the visit.</summary>
    [Test]
    public async Task MedicTakesAndStowsDefibrillator()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid medic = default;
        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, 6, 6);
            medic = em.SpawnAttachedTo("MobMercenarySpecialistMedic", NumobTestKit.Tile(map, 2, 2));
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            var inventory = em.System<MobInventorySystem>();
            var items = em.System<MobItemUseSystem>();
            var query = new MobItemQuery(new EntityWhitelist { Components = new[] { "Defibrillator" } }, MobItemSources.Carried);
            Assert.That(items.TryFindItem(medic, query, out var defib), Is.True);
            Assert.That(inventory.TryGetHeldGun(medic, out var before), Is.True);
            var take = new MobTakeItemOperator();
            IoCManager.InjectDependencies(take);
            take.Initialize(em.EntitySysManager);
            var board = em.GetComponent<HTNComponent>(medic).Blackboard;
            board.SetValue(take.Key, defib);
            Assert.That(take.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Finished));
            Assert.That(em.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().GetActiveItem(medic), Is.EqualTo(defib));

            em.System<MobAidSystem>().End(medic, medic, defib);
            Assert.That(inventory.TryGetHeldGun(medic, out var after), Is.True);
            Assert.That(after, Is.EqualTo(before));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyOneWorkerStartsFetchingALooseItem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var boards = new List<NPCBlackboard>();
        var plans = new List<Task<(bool Valid, Dictionary<string, object>? Effects)>>();
        MobFindItemOperator find = default!;
        EntityUid item = default;
        await server.WaitPost(() => NumobTestKit.Floor(pair, map, 6, 3, gravity: true));
        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            find = new MobFindItemOperator
            {
                Whitelist = new EntityWhitelist { Components = new[] { "Stack" } },
                Sources = MobItemSources.Ground,
            };
            IoCManager.InjectDependencies(find);
            find.Initialize(em.EntitySysManager);
            item = em.SpawnAttachedTo("SheetSteel1", NumobTestKit.Tile(map, 4, 1));
            for (var i = 0; i < 2; i++)
            {
                var mob = NumobTestKit.Mob(em, "WGMobCivilian", NumobTestKit.Tile(map, 1, i));
                var board = em.GetComponent<HTNComponent>(mob).Blackboard;
                boards.Add(board);
                plans.Add(find.Plan(board, default));
            }
        });

        // Both workers plan before either claims the item. Pathfinding completes on subsequent server ticks.
        var pending = Task.WhenAll(plans);
        for (var tick = 0; tick < 120 && !pending.IsCompleted; tick++)
            await server.WaitRunTicks(1);
        Assert.That(pending.IsCompleted, "The workers never finished checking their paths.");
        var results = await pending;
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < boards.Count; i++)
            {
                Assert.That(results[i].Valid);
                Assert.That(results[i].Effects![find.Key], Is.EqualTo(item));
                boards[i].SetValue(find.Key, item);
            }

            var a = boards[0];
            var b = boards[1];
            find.Startup(a);
            find.Startup(b);
            Assert.That(find.Update(a, 0), Is.EqualTo(HTNOperatorStatus.Finished));
            Assert.That(find.Update(b, 0), Is.EqualTo(HTNOperatorStatus.Failed));
            find.PlanShutdown(b);
            var errands = em.System<MobErrandSystem>();
            Assert.That(errands.Claimant(item), Is.EqualTo(a.GetValue<EntityUid>(NPCBlackboard.Owner)));
            find.PlanShutdown(a);
            Assert.That(errands.Claimant(item), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FindTakesAnyComponentAndRejectsOnlyOnFailureTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var errands = entMan.System<MobErrandSystem>();
            var mob = entMan.SpawnAttachedTo("MobCow", map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            // Nothing on the map has the first component, so only the second can match.
            var sheet = entMan.SpawnAttachedTo("SheetSteel1", map.GridCoords);

            var find = new MobFindEntityOperator
            {
                Whitelist = new EntityWhitelist { Components = new[] { "ExplodeOnTrigger", "Stack" } },
                Placement = MobFindPlacement.Loose,
                Reject = TimeSpan.FromSeconds(30),
                Key = "WGTestFind",
                CoordinatesKey = "WGTestFindCoordinates",
            };
            IoCManager.InjectDependencies(find);
            find.Initialize(entMan.EntitySysManager);

            var blackboard = entMan.GetComponent<HTNComponent>(mob).Blackboard;
            var (valid, effects) = find.Plan(blackboard, default).GetAwaiter().GetResult();
            Assert.That(valid, "the find skipped a thing with the whitelist's second component");
            Assert.That(effects![find.Key], Is.EqualTo(sheet));

            blackboard.SetValue(find.Key, sheet);
            find.PlanShutdown(blackboard);
            Assert.That(errands.Free(mob, sheet), "a plan cut off set its thing aside");

            blackboard.SetValue(find.Key, sheet);
            blackboard.SetValue(NumobBlackboard.PlanFailed, true);
            find.PlanShutdown(blackboard);
            blackboard.Remove<bool>(NumobBlackboard.PlanFailed);
            Assert.That(errands.Free(mob, sheet), Is.False, "a failed plan did not set its thing aside");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// One registry holds every mob claim: a cover tile one mob claims is taken for the others and shows in their
    /// spacing, a medic-style claim lasts until released, and a decision another module names is logged and counted.
    /// </summary>
    [Test]
    public async Task OneRegistryHoldsTileAndHeldClaimsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var errands = entMan.System<MobErrandSystem>();
            var numob = entMan.System<NumobSystem>();
            var first = entMan.SpawnAttachedTo("MobCow", map.GridCoords);
            var second = entMan.SpawnAttachedTo("MobCow", map.GridCoords);
            var patient = entMan.SpawnAttachedTo("SheetSteel1", map.GridCoords);
            var grid = map.Grid.Owner;
            var tile = new Vector2i(2, 0);

            Assert.That(errands.TryClaimTile(first, grid, tile, TimeSpan.FromSeconds(6)));
            Assert.That(errands.TryClaimTile(second, grid, tile, TimeSpan.FromSeconds(6)), Is.False,
                "a live tile claim was taken over");
            Assert.That(errands.TileClaimedByOther(second, grid, tile), "another mob's cover tile read as free");
            Assert.That(errands.TileClaimedByOther(first, grid, tile), Is.False, "a mob was kept off its own tile");

            var avoid = new List<System.Numerics.Vector2>();
            errands.AddOtherTileClaims(second, grid, new System.Numerics.Vector2(0.5f, 0.5f), 5f, avoid);
            Assert.That(avoid, Has.Count.EqualTo(1), "another mob's claimed tile was left out of the spacing");
            avoid.Clear();
            errands.AddOtherTileClaims(first, grid, new System.Numerics.Vector2(0.5f, 0.5f), 5f, avoid);
            Assert.That(avoid, Is.Empty, "a mob spaced itself from its own tile");

            Assert.That(errands.TryClaim(first, patient), Is.True);
            Assert.That(errands.Claimant(patient), Is.EqualTo(first));
            Assert.That(errands.TryClaim(second, patient), Is.False);
            Assert.That(errands.Claimant(patient), Is.EqualTo(first), "a held claim was taken without a release");
            errands.Release(first, patient);
            Assert.That(errands.Claimant(patient), Is.Null, "a released claim still stood");

            var ai = entMan.EnsureComponent<NumobComponent>(first);
            numob.Log(first, "WGTestDecision");
            numob.Log(first, MobDecisionKind.Patrol);
            Assert.That(ai.Counts.GetValueOrDefault("WGTestDecision"), Is.EqualTo(1), "a named decision was not counted");
            Assert.That(ai.Counts.GetValueOrDefault(nameof(MobDecisionKind.Patrol)), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A claim carries its purpose, priority and revision: a higher priority takes a thing over, an equal or lower one
    /// is refused, a lookup by another purpose sees nothing, and a release for an older revision leaves a newer claim.
    /// </summary>
    [Test]
    public async Task ClaimPurposePriorityAndRevisionTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var errands = entMan.System<MobErrandSystem>();
            var sitter = entMan.SpawnAttachedTo("MobCow", map.GridCoords);
            var pilot = entMan.SpawnAttachedTo("MobCow", map.GridCoords);
            var chair = entMan.SpawnAttachedTo("Chair", map.GridCoords);

            Assert.That(errands.TryClaim(sitter, chair, MobClaimPurpose.Sitting, 0, revision: 1));
            Assert.That(errands.Claimant(chair, MobClaimPurpose.Sitting), Is.EqualTo(sitter));
            Assert.That(errands.Claimant(chair, MobClaimPurpose.Treatment), Is.Null, "a claim answered for another purpose");
            Assert.That(errands.ClaimedByOther(pilot, chair, 30), Is.False, "a lower claim held off a higher one");

            Assert.That(errands.TryClaim(pilot, chair, MobClaimPurpose.Sitting, 30, revision: 2));
            Assert.That(errands.Claimant(chair), Is.EqualTo(pilot), "a higher priority did not take the chair over");
            Assert.That(errands.TryClaim(sitter, chair, MobClaimPurpose.Sitting, 30), Is.False,
                "an equal priority took a live claim over");

            errands.Release(pilot, chair, 1);
            Assert.That(errands.Claimant(chair), Is.EqualTo(pilot), "a release for an older revision dropped the newer claim");
            errands.Release(pilot, chair, 2);
            Assert.That(errands.Claimant(chair), Is.Null);

            errands.TryClaim(sitter, chair, MobClaimPurpose.Sitting);
            entMan.DeleteEntity(sitter);
            Assert.That(errands.Claimant(chair), Is.Null, "a deleted mob's claim still stood");
        });

        await pair.CleanReturnAsync();
    }
}
