#nullable enable
using Content.Server._NF.Medical.Components;
using Content.Server._WG.Chimera;
using Content.Server.Body.Systems;
using Content.Server.Polymorph.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Chimera;

/// <summary>
/// Report 1921: a medical bounty patient turned into a fleshbeast came back out of it every time it died, so it farmed
/// fleshbeasts forever. Letoferol must not turn one.
/// </summary>
[TestFixture]
[TestOf(typeof(DropOriginalBodyOnDeathSystem))]
public sealed class ChimeraMedicalBountyTest
{
    private const string BodyProto = "MobHuman";

    [Test]
    public async Task BountyPatientDoesntTurn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        var patient = EntityUid.Invalid;
        var control = EntityUid.Invalid;
        var patientsBefore = 0;

        await server.WaitAssertion(() =>
        {
            patient = entMan.SpawnAttachedTo(BodyProto, map.GridCoords);
            entMan.AddComponent<MedicalBountyComponent>(patient);
            patientsBefore = Count<MedicalBountyComponent>(entMan);

            Assert.That(entMan.System<DropOriginalBodyOnDeathSystem>().CanTurn(patient), Is.False,
                "Letoferol may turn a medical bounty patient.");

            // The same body without the marker, so the ticks below are shown to be enough to turn one.
            control = entMan.SpawnAttachedTo(BodyProto, map.GridCoords);

            foreach (var body in new[] { patient, control })
            {
                // Wolfmed bodies die of their wounds over time, not on a damage threshold.
                entMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
                var bloodstream = entMan.System<BloodstreamSystem>();
                Assert.That(bloodstream.TryAddToChemicals(body, new Solution("NaturalLetoferol", FixedPoint2.New(30))),
                    Is.True);
                Assert.That(bloodstream.TryAddToChemicals(body, new Solution("Letoferol", FixedPoint2.New(20))),
                    Is.True);
            }
        });

        await pair.RunTicksSync(150);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(TurnedFrom(entMan, control), Is.True,
                    "The unmarked body didn't turn, so the test proves nothing.");
                Assert.That(TurnedFrom(entMan, patient), Is.False, "The medical bounty patient turned into a fleshbeast.");
                Assert.That(entMan.Deleted(patient), Is.False, "The patient was deleted.");
                Assert.That(entMan.GetComponent<TransformComponent>(patient).MapUid, Is.EqualTo(map.MapUid),
                    "The patient left the map, as a turned body does.");
                Assert.That(Count<MedicalBountyComponent>(entMan), Is.EqualTo(patientsBefore),
                    "The number of medical bounty patients changed.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whether a polymorph was made from the body.</summary>
    private static bool TurnedFrom(IEntityManager entMan, EntityUid body)
    {
        var query = entMan.EntityQueryEnumerator<PolymorphedEntityComponent>();
        while (query.MoveNext(out _, out var polymorph))
        {
            if (polymorph.Parent == body)
                return true;
        }

        return false;
    }

    private static int Count<T>(IEntityManager entMan) where T : IComponent
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<T>();
        while (query.MoveNext(out _, out _))
        {
            count++;
        }

        return count;
    }
}
