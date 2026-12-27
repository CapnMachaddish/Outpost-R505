using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Internals;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>A limb blown off a chassis leaves no flesh stump, and a body that can't act can't work its internals.</summary>
[TestFixture]
public sealed class WolfmedBugfixPassTest : WolfmedGameTest
{
    [Test]
    public async Task ChassisAmputationLeavesNoStumpTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var graph = entities.System<SharedBodySystem>();
            var wounds = entities.System<WoundSystem>();
            var ipc = entities.SpawnAttachedTo("MobIPC", map.GridCoords);
            var host = entities.GetComponent<WoundHostComponent>(ipc);
            var torso = graph.GetBodyChildrenOfType(ipc, BodyPartType.Torso).Single().Id;
            var arm = graph.GetBodyChildrenOfType(ipc, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;

            Assert.That(entities.System<AmputationSystem>().TryAmputate(ipc, arm), Is.True);
            Assert.That(wounds.GetWounds(torso).Any(wound =>
                    wound.Comp.Prototype == host.AmputationConsequenceWound || wound.Comp.Prototype == host.DismembermentWound),
                Is.False, "a chassis kept a flesh stump.");
        });
    }

    [Test]
    public async Task DeadBodyCannotToggleInternalsTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var inventory = entities.System<InventorySystem>();
            Assert.That(inventory.SpawnItemInSlot(mob, "mask", "ClothingMaskBreath", silent: true, force: true));
            Assert.That(inventory.SpawnItemInSlot(mob, "belt", "OxygenTankFilled", silent: true, force: true));

            // Alive, it works: on and back off.
            var alive = new ToggleInternalsAlertEvent();
            entities.EventBus.RaiseLocalEvent(mob, (object) alive, true);
            Assert.That(alive.Handled, Is.True, "a living body could not work its internals.");
            var off = new ToggleInternalsAlertEvent();
            entities.EventBus.RaiseLocalEvent(mob, (object) off, true);

            entities.System<MobStateSystem>().ChangeMobState(mob, MobState.Dead);
            var toggle = new ToggleInternalsAlertEvent();
            entities.EventBus.RaiseLocalEvent(mob, (object) toggle, true);
            Assert.That(toggle.Handled, Is.False, "a dead body worked its internals.");
        });
    }
}
