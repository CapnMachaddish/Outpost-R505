#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Cloning;
using Content.Server._WG.Moyo;
using Content.Server.Materials;
using Content.Shared.Body.Systems;
using Content.Shared.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A medic asked on 2026-12-02 whether a Moyo can be cloned. It can, as anyone is: the body scanner takes its record
/// and the pod grows a whole Moyo from it with the body gone, deep-blue, all ten parts and all five organs.
/// </summary>
[TestFixture]
public sealed class MoyoCloningTest
{
    private static readonly string[] Organs =
    {
        "WGOrganMoyoDeepCore", "WGOrganMoyoEyes", "WGOrganMoyoMacrochondria", "WGOrganMoyoStomach", "WGOrganMoyoVent",
    };

    [Test]
    public async Task MoyoIsClonedFromItsRecordTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var cloning = entMan.System<GeneticCloningSystem>();
            var minds = entMan.System<SharedMindSystem>();
            var bodies = entMan.System<SharedBodySystem>();

            var source = entMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            var session = server.PlayerMan.Sessions.First();
            var mind = minds.CreateMind(session.UserId, "Tester");
            minds.TransferTo(mind, source, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);

            var record = cloning.CreateRecord(source, out var failReason);
            Assert.That(record, Is.Not.Null, $"The body scanner refused a Moyo: {failReason}");

            var pod = entMan.SpawnAttachedTo("CloningPod", map.GridCoords);
            var podComp = entMan.GetComponent<CloningPodComponent>(pod);
            entMan.System<MaterialStorageSystem>().TryChangeMaterialAmount(pod, podComp.RequiredMaterial, 100000);

            // The body is gone: the record is all the pod has.
            entMan.DeleteEntity(source);
            Assert.That(cloning.TryCloning(pod, record!, podComp), Is.True, "The pod refused a Moyo's record.");
            var clone = podComp.BodyContainer.ContainedEntity;
            Assert.That(clone, Is.Not.Null, "The pod holds no clone.");

            var grown = bodies.GetBodyOrgans(clone!.Value)
                .Select(organ => entMan.GetComponent<MetaDataComponent>(organ.Id).EntityPrototype?.ID)
                .ToList();
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(clone.Value).Species.Id, Is.EqualTo("WGMoyo"), "The clone is not a Moyo.");
                Assert.That(entMan.HasComponent<WGMoyoDeepBlueComponent>(clone.Value), "The clone has no deep-blue.");
                Assert.That(bodies.GetBodyChildren(clone.Value).Count(), Is.EqualTo(10), "The clone is missing parts.");
                Assert.That(grown, Is.EquivalentTo(Organs), "The clone does not have a Moyo's five organs.");
            });

            entMan.DeleteEntity(clone.Value);
            entMan.DeleteEntity(pod);
            entMan.DeleteEntity(mind);
        });

        await pair.CleanReturnAsync();
    }
}
