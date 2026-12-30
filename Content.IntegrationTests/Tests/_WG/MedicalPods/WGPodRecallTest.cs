#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._NF.Medical.Components;
using Content.Server._WG.MedicalPods;
using Content.Server.Station.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared.Salvage.Fulton;
using Content.Shared.Station.Components;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.MedicalPods;

/// <summary>
/// A recalled pod goes up from where it was found and lands at the pad, where it opens for a medic and nobody else. Its
/// patient can't be sent in again.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPodRecallSystem))]
public sealed class WGPodRecallTest : WolfmedGameTest
{
    [Test]
    public async Task RecallTest()
    {
        var map = await CreateTestMap();
        EntityUid pod = default, patient = default, finder = default, station = default;

        await Server.WaitAssertion(() =>
        {
            var recall = SEntMan.System<WGPodRecallSystem>();
            var storage = SEntMan.System<EntityStorageSystem>();

            // Found adrift, off the grid the pad is on.
            var adrift = new EntityCoordinates(map.MapUid, new System.Numerics.Vector2(400f, 400f));
            finder = SEntMan.SpawnAttachedTo("MobHuman", adrift);
            pod = SEntMan.SpawnAttachedTo("MedicalPod", adrift);
            patient = SEntMan.SpawnAttachedTo("MobHuman", adrift);
            SEntMan.AddComponent<MedicalBountyComponent>(patient);
            Assert.That(storage.Insert(patient, pod), Is.True);

            var recallable = (pod, SEntMan.GetComponent<WGPodRecallComponent>(pod));
            Assert.That(recall.TryRecall(recallable, finder), Is.False, "a recall with nowhere to land.");

            station = SEntMan.SpawnAttachedTo(null, map.GridCoords);
            SEntMan.EnsureComponent<StationDataComponent>(station);
            SEntMan.System<StationSystem>().AddGridToStation(station, map.Grid);
            SEntMan.SpawnAttachedTo("WGMedicalPodPad", map.GridCoords);

            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(pod, new EntityCoordinates(map.MapUid, new System.Numerics.Vector2(60f, 60f)));
            Assert.That(recall.TryRecall(recallable, finder), Is.False, "a pod a short walk from the medbay was sent in.");
            transform.SetCoordinates(pod, adrift);
            Assert.That(recall.TryRecall(recallable, finder), Is.True);
            SEntMan.GetComponent<FultonedComponent>(pod).NextFulton = TimeSpan.Zero;
        });

        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var storage = SEntMan.System<EntityStorageSystem>();
            Assert.That(SEntMan.GetComponent<TransformComponent>(pod).GridUid, Is.EqualTo(map.Grid.Owner), "the pod never landed.");

            Assert.That(storage.TryOpenStorage(finder, pod), Is.False, "a landed pod opened for its finder.");
            var recalled = SEntMan.GetComponent<WGRecalledPodComponent>(pod);
            Assert.That(recalled.Fee, Is.GreaterThan(0), "the finder is owed nothing.");

            var medic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(medic);
            Assert.That(storage.TryOpenStorage(medic, pod), Is.True, "a landed pod stayed shut for a medic.");
            Assert.That(SEntMan.HasComponent<WGPodPatientClaimedComponent>(patient), Is.True, "opening the pod claimed nobody.");
            Assert.That(recalled.Fee, Is.Zero, "the fee could be paid twice.");
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var storage = SEntMan.System<EntityStorageSystem>();
            SEntMan.System<SharedTransformSystem>().SetCoordinates(pod,
                new EntityCoordinates(map.MapUid, new System.Numerics.Vector2(400f, 400f)));
            storage.CloseStorage(pod);
            storage.Insert(patient, pod);
            Assert.That(SEntMan.System<WGPodRecallSystem>().TryRecall((pod, SEntMan.GetComponent<WGPodRecallComponent>(pod)), finder),
                Is.False, "a claimed patient was sent in again.");
            SEntMan.DeleteEntity(station);
        });
    }
}
