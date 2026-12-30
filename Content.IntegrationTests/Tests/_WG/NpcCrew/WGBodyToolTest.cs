using System.Linq;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server.Medical.BiomassReclaimer;
using Content.Shared._WG.NpcCrew;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Medical;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>
/// A crewman can pry, but its body is no crowbar for whoever drags it: put into a biomass reclaimer, it does not
/// take the reclaimer apart.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBodyToolSystem))]
public sealed class WGBodyToolTest
{
    [Test]
    public async Task DraggedBodyIsNotAToolTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var tools = entMan.System<SharedToolSystem>();
            var reclaimer = entMan.SpawnAttachedTo("BiomassReclaimer", map.GridCoords);
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var body = entMan.SpawnAttachedTo("WGMobCrewBodyHuman", map.GridCoords);

            Assert.That(tools.HasQuality(body, "Prying"), Is.True, "the crewman can no longer pry at all");
            Assert.Multiple(() =>
            {
                Assert.That(tools.UseTool(body, user, reclaimer, 0f, "Prying", new CableCuttingFinishedEvent()), Is.False,
                    "a dragged body pried the reclaimer");
                Assert.That(tools.UseTool(body, body, reclaimer, 0f, "Prying", new CableCuttingFinishedEvent()), Is.True,
                    "a crewman cannot pry for itself");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A dead crewman dragged onto a biomass reclaimer goes in, instead of the reclaimer's deconstruction taking the drag.</summary>
    [TestCase("WGMobCrewBodyHuman")]
    [TestCase("WGMobCrewDeckhand")]
    public async Task DeadBodyGoesIntoReclaimerTest(string crewman)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid reclaimer = default;
        EntityUid user = default;
        EntityUid body = default;

        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, 5, 3, gravity: true);
            reclaimer = entMan.SpawnAttachedTo("BiomassReclaimer", NumobTestKit.Tile(map, 2, 1));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(reclaimer, false);
            user = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 1, 1));
            body = entMan.SpawnAttachedTo(crewman, NumobTestKit.Tile(map, 1, 1));
            entMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
        });
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            var mass = entMan.GetComponent<PhysicsComponent>(body).FixturesMass;
            Assert.That(mass, Is.GreaterThan(0f));
            entMan.GetComponent<BiomassReclaimerComponent>(reclaimer).BaseInsertionDelay = 0.3f / mass;

            var ev = new DragDropTargetEvent(user, body);
            entMan.EventBus.RaiseLocalEvent(reclaimer, ref ev);
            Assert.That(ev.Handled, Is.True, "the drag did nothing");
            Assert.That(entMan.GetComponent<DoAfterComponent>(user).DoAfters.Values.Any(d => d.Args.Event is ReclaimerDoAfterEvent),
                Is.True, "the reclaimer never started taking the body");
        });

        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(body), Is.False, "the body did not go in");
            Assert.That(entMan.HasComponent<ActiveBiomassReclaimerComponent>(reclaimer), Is.True, "the reclaimer is not running");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>No role's kit makes a crewman read as an item with tool uses when examined.</summary>
    [Test]
    public async Task CrewKitsHideToolQualitiesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var protoMan = server.ResolveDependency<IPrototypeManager>();
            var factory = server.EntMan.ComponentFactory;
            Assert.Multiple(() =>
            {
                foreach (var role in protoMan.EnumeratePrototypes<WGCrewRolePrototype>())
                {
                    if (role.Kit is { } kit && protoMan.Index(kit).TryComp(out ToolComponent tool, factory))
                        Assert.That(tool.HideQualities, Is.True, $"{kit}, the kit of {role.ID}, shows its tool qualities");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
