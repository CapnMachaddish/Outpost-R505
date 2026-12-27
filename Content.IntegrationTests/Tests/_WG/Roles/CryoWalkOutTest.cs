#nullable enable
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Roles;
using Content.Shared.Movement.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Roles;

/// <summary>Someone back from cryosleep walks out of the pod; someone the pod is about to store does not (report 2686).</summary>
[TestFixture]
[TestOf(typeof(WGCryoWalkOutSystem))]
public sealed class CryoWalkOutTest
{
    [Test]
    public async Task MovingLeavesThePod()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var cryo = entMan.System<CryoSleepSystem>();
            var pod = entMan.SpawnAttachedTo("MachineCryoSleepPod", map.GridCoords);
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var comp = entMan.GetComponent<CryoSleepComponent>(pod);

            void Move()
            {
                var ev = new ContainerRelayMovementEntityEvent(body);
                entMan.EventBus.RaiseLocalEvent(pod, ref ev);
            }

            Assert.That(cryo.InsertBody(body, comp, false), Is.True);
            Move();
            Assert.That(comp.BodyContainer.ContainedEntity, Is.EqualTo(body), "A key held on the way in threw them out.");
            Assert.That(cryo.EjectBody(pod, comp), Is.True);

            // As a body is put back when its player returns: in the pod, with nothing waiting to store it.
            Assert.That(entMan.System<SharedContainerSystem>().Insert(body, comp.BodyContainer), Is.True);
            Move();
            Assert.That(comp.BodyContainer.ContainedEntity, Is.Null, "They were stuck in the pod.");

            entMan.DeleteEntity(body);
            entMan.DeleteEntity(pod);
        });

        await pair.CleanReturnAsync();
    }
}
