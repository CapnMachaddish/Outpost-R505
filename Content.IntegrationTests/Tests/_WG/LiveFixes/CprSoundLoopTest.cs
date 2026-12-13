#nullable enable
using System.Linq;
using Content.Server.Medical.CPR;
using Content.Shared.DoAfter;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Stopping CPR with the verb stops its sound, which otherwise looped on through reconnects.</summary>
[TestFixture]
[TestOf(typeof(CPRSystem))]
public sealed class CprSoundLoopTest
{
    [Test]
    public async Task UsingTheVerbAgainStopsTheSound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var loc = server.ResolveDependency<ILocalizationManager>();

        EntityUid patient = default, rescuer = default;
        CPRTrainingComponent training = default!;

        await server.WaitAssertion(() =>
        {
            var coords = new MapCoordinates(0, 0, map.MapId);
            patient = entMan.Spawn("MobHuman", coords);
            rescuer = entMan.Spawn("MobHuman", coords);
            entMan.System<MobStateSystem>().ChangeMobState(patient, MobState.Critical);
            training = entMan.GetComponent<CPRTrainingComponent>(rescuer);

            Press(entMan, loc, rescuer, patient);
            Assert.That(InCpr(entMan, rescuer), "The rescuer never started CPR.");
            Assert.That(entMan.EntityExists(training.CPRPlayingStream), "Starting CPR played no sound.");

            Press(entMan, loc, rescuer, patient);
        });

        // A stopped sound is deleted at the end of the tick, not at once.
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(InCpr(entMan, rescuer), Is.False, "The second press did not stop CPR.");
                Assert.That(training.CPRPlayingStream, Is.Null, "Stopped CPR still holds a sound.");
                Assert.That(LoopsOn(entMan, rescuer), Is.Zero, "Stopped CPR left its sound looping.");
            });

            entMan.DeleteEntity(rescuer);
            entMan.DeleteEntity(patient);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whether a do-after is still running; a cancelled one lingers in the list for a while.</summary>
    private static bool InCpr(IEntityManager entMan, EntityUid rescuer)
    {
        return entMan.TryGetComponent<DoAfterComponent>(rescuer, out var comp)
            && comp.DoAfters.Values.Any(d => !d.Cancelled && !d.Completed);
    }

    private static int LoopsOn(IEntityManager entMan, EntityUid rescuer)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<AudioComponent, TransformComponent>();
        while (query.MoveNext(out _, out var audio, out var xform))
        {
            if (xform.ParentUid == rescuer && audio.Params.Loop)
                count++;
        }

        return count;
    }

    private static void Press(IEntityManager entMan, ILocalizationManager loc, EntityUid rescuer, EntityUid patient)
    {
        var verbs = entMan.System<SharedVerbSystem>();
        var name = loc.GetString("cpr-verb");
        var verb = verbs.GetLocalVerbs(patient, rescuer, typeof(InnateVerb)).FirstOrDefault(v => v.Text == name);
        Assert.That(verb, Is.Not.Null, "The rescuer has no CPR verb on the patient.");
        verbs.ExecuteVerb(verb!, rescuer, patient);
    }
}
