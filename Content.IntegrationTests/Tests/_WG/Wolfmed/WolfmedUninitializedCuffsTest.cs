using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>A client deletes a body that failed to load, before its cuff container was made.</summary>
[TestFixture]
[TestOf(typeof(SharedCuffableSystem))]
public sealed class WolfmedUninitializedCuffsTest
{
    /// <summary>The parts of a body that was never initialized come off it without an exception.</summary>
    [Test]
    public async Task DeleteUninitializedBodyWithPartsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var body = entMan.CreateEntityUninitialized("MobHuman");
            var torso = entMan.Spawn("TorsoHuman");
            var root = containers.EnsureContainer<ContainerSlot>(body, SharedBodySystem.BodyRootContainerId);

            Assert.That(containers.Insert(torso, root, force: true), "Precondition: the torso didn't go in.");
            Assert.That(entMan.GetComponent<BodyPartComponent>(torso).Body, Is.EqualTo(body),
                "Precondition: the torso isn't part of the body.");
            Assert.That(entMan.HasComponent<BodyComponent>(body) && entMan.GetComponent<CuffableComponent>(body).Container == null,
                "Precondition: the body already has its cuff container.");

            Assert.DoesNotThrow(() => entMan.DeleteEntity(body), "Deleting the body threw.");
            Assert.That(entMan.EntityExists(body), Is.False, "The body is still there.");
        });

        await pair.CleanReturnAsync();
    }
}
