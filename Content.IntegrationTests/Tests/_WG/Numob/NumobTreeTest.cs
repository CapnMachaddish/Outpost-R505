using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.Preconditions;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// A family can run its own root, every numob node says which components it needs, the family roots only hold
/// branches their traits can run, and the chance node behaves.
/// </summary>
[TestFixture]
[TestOf(typeof(NumobRequirementsSystem))]
public sealed class NumobTreeTest
{
    // A cow: in the Livestock family, which has its own root.
    private const string Livestock = "MobCow";
    private const string LivestockRoot = "WGNumobLivestockCompound";

    [Test]
    public async Task FamilyRunsItsOwnRootTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var mob = entMan.SpawnAttachedTo(Livestock, map.GridCoords);
            var htn = entMan.GetComponent<HTNComponent>(mob);
            var ai = entMan.EnsureComponent<NumobComponent>(mob);

            Assert.Multiple(() =>
            {
                Assert.That(ai.ActiveFamily?.Id, Is.EqualTo("Livestock"), "the cow is not livestock");
                Assert.That(ai.ActiveRoot?.Id, Is.EqualTo(LivestockRoot), "the family root was not chosen");
                Assert.That(htn.RootTask.Task, Is.EqualTo(LivestockRoot), "the family root was not swapped in");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FamilyRootsAreLiveTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var requirements = server.EntMan.System<NumobRequirementsSystem>();
            var prototypes = server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
            foreach (var compound in prototypes.EnumeratePrototypes<HTNCompoundPrototype>())
            {
                if (!compound.ID.StartsWith("WG", StringComparison.Ordinal))
                    continue;

                foreach (var branch in compound.Branches)
                    Assert.That(branch.Tasks.SkipLast(1).OfType<HTNCompoundTask>(), Is.Empty,
                        $"{compound.ID} would run a later task ahead of the subtree.");
            }

            Assert.That(requirements.Validate(), Is.Empty, "a family root has branches its traits can't run");

            // Every branch of the default root is one some mob can run, and a mob with nothing runs few of them.
            var all = server.EntMan.ComponentFactory.AllRegisteredTypes
                .Select(t => server.EntMan.ComponentFactory.GetComponentName(t))
                .ToHashSet();
            var problems = new List<string>();
            requirements.CheckRoot(NumobSystem.DefaultRoot.Id, all, problems, "Every component");
            Assert.That(problems, Is.Empty, "the default root has a branch nothing can run");

            requirements.CheckRoot(NumobSystem.DefaultRoot.Id, new HashSet<string>(), problems, "No component");
            Assert.That(problems, Is.Not.Empty, "a mob with no components could run every branch");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Each family numob runs on the default root, judged by its own traits: its members can fight and can pass the time
    /// between fights. The family roots are checked branch by branch in <see cref="FamilyRootsAreLiveTest"/>.
    /// </summary>
    [Test]
    public async Task DefaultRootFamiliesCanFightAndIdleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var protoMan = server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
            var numob = server.EntMan.System<NumobSystem>();
            var requirements = server.EntMan.System<NumobRequirementsSystem>();
            var checkedAny = false;
            Assert.Multiple(() =>
            {
                foreach (var family in protoMan.EnumeratePrototypes<MobFamilyPrototype>())
                {
                    if (family.Root != null || !family.Convert && !family.Always)
                        continue;

                    checkedAny = true;
                    var components = numob.TraitComponents(family);
                    if (family.Whitelist?.Components is { } names)
                        components.UnionWith(names);

                    var live = new Dictionary<string, bool>();
                    Assert.That(requirements.IsLive("WGNumobCombatCompound", components, live),
                        $"the {family.ID} family's traits can't run any fight on the default root");
                    Assert.That(requirements.IsLive("WGNumobQuietCompound", components, live),
                        $"the {family.ID} family's traits can't run anything between fights on the default root");
                }
            });
            Assert.That(checkedAny, "no family runs the default root");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public void EveryNodeDeclaresRequirementsTest()
    {
        // Every Wolfgate node, so the family checks know what crew, intent, trader and other trees need too. Only
        // numob's own operators must be MobOperators, which refuse to plan without what they need.
        var nodes = typeof(NumobSystem).Assembly.GetTypes()
            .Where(t => !t.IsAbstract
                && t.Namespace?.StartsWith("Content.Server._WG") == true
                && (typeof(HTNPrecondition).IsAssignableFrom(t) || typeof(HTNOperator).IsAssignableFrom(t)))
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Is.Not.Empty);
            foreach (var node in nodes)
            {
                Assert.That(NumobRequirements.Declares(node), $"{node.Name} does not say which components it needs");
                if (typeof(HTNOperator).IsAssignableFrom(node) && node.Namespace!.StartsWith("Content.Server._WG.Numob"))
                    Assert.That(typeof(MobOperator).IsAssignableFrom(node), $"{node.Name} is not a MobOperator");
            }
        });
    }

    [Test]
    public async Task OperatorNeedsItsComponentsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var blackboard = Blackboard(entMan.SpawnAttachedTo(null, map.GridCoords));

            // Bolt needs senses, which a bare entity lacks.
            var bolt = new MobPickBoltOperator();
            bolt.Initialize(entMan.EntitySysManager);
            var (valid, effects) = bolt.Plan(blackboard, default).GetAwaiter().GetResult();
            Assert.Multiple(() =>
            {
                Assert.That(valid, Is.False, "the operator planned without its components");
                Assert.That(effects, Is.Null);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChanceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var blackboard = Blackboard(entMan.SpawnAttachedTo(null, map.GridCoords));
            var never = new MobChancePrecondition { Chance = 0f };
            var always = new MobChancePrecondition { Chance = 1f };
            never.Initialize(entMan.EntitySysManager);
            always.Initialize(entMan.EntitySysManager);

            for (var i = 0; i < 50; i++)
            {
                Assert.That(never.IsMet(blackboard), Is.False, "a chance of 0 passed");
                Assert.That(always.IsMet(blackboard), "a chance of 1 failed");
            }
        });

        await pair.CleanReturnAsync();
    }

    private static NPCBlackboard Blackboard(EntityUid owner)
    {
        var blackboard = new NPCBlackboard();
        blackboard.SetValue(NPCBlackboard.Owner, owner);
        return blackboard;
    }
}
