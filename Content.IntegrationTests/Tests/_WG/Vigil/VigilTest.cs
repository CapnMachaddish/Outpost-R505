#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.Numob;
using Content.Server._WG.Vigil;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Numob;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared._WG.Vigil;
using Content.Shared.Atmos;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Vigil;

/// <summary>An Avali listening with its eyes shut hears runners in range, not the hidden, and stops at a step or a bang.</summary>
[TestFixture]
[TestOf(typeof(WGVigilSystem))]
public sealed class VigilTest
{
    [Test]
    public async Task HearsRunnersUntilAStep()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var vigils = entMan.System<WGVigilSystem>();

        EntityUid avali = default, near = default, far = default, cloaked = default;
        await server.WaitAssertion(() =>
        {
            avali = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            near = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(3f, 0f)));
            far = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(12f, 0f)));
            cloaked = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0f, 3f)));
            entMan.EnsureComponent<StealthComponent>(cloaked);

            Assert.That(vigils.TryStart((avali, entMan.GetComponent<WGVigilComponent>(avali))), Is.False, "it listens in a vacuum");
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            Assert.That(vigils.TryStart((avali, entMan.GetComponent<WGVigilComponent>(avali))), Is.True);
            Assert.That(entMan.HasComponent<WGVigilActiveComponent>(avali), Is.False, "it began at once");
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGVigilActiveComponent>(avali, out var active), Is.True, "it never began");
            Assert.That(entMan.GetComponent<BlindableComponent>(avali).IsBlind, Is.True, "it can still see");

            foreach (var runner in new[] { avali, near, far, cloaked })
            {
                var step = new MobFootstepEvent(runner);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref step);
            }

            Assert.That(active!.Contacts.Keys, Is.EquivalentTo(new[] { near }), "it heard the wrong runners");

            // Signed speech makes no sound. Spoken words do.
            active.Contacts.Remove(near);
            Speak(near, "Sign");
            Assert.That(active.Contacts, Is.Empty, "it heard signs");
            Speak(near, "TauCetiBasic");

            Assert.That(active.Contacts.Keys, Is.EquivalentTo(new[] { near }), "it heard the wrong ones");
            Assert.That((active.Contacts[near].Offset - new Vector2(3f, 0f)).Length(), Is.LessThanOrEqualTo(1.01f), "the place is too far off");

            entMan.System<SharedTransformSystem>().SetCoordinates(avali, map.GridCoords.Offset(new Vector2(0.4f, 0f)));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGVigilActiveComponent>(avali), Is.False, "a step did not end it");
            Assert.That(entMan.GetComponent<BlindableComponent>(avali).IsBlind, Is.False, "its eyes stayed shut");
        });

        await pair.CleanReturnAsync();
        return;

        void Speak(EntityUid speaker, string language)
        {
            var ev = new EntitySpokeEvent(speaker, "test", null, false, server.ProtoMan.Index<LanguagePrototype>(language));
            entMan.EventBus.RaiseLocalEvent(speaker, ev, true);
        }
    }

    [Test]
    public async Task AGunshotDeafensForAMoment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var vigils = entMan.System<WGVigilSystem>();

        EntityUid avali = default, shooter = default;
        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            avali = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            shooter = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4f, 0f)));
            Assert.That(vigils.TryStart((avali, entMan.GetComponent<WGVigilComponent>(avali))), Is.True);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var quiet = new MobGunHeardEvent(shooter, shooter, true, map.GridCoords);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref quiet);
            Assert.That(entMan.HasComponent<DeafComponent>(avali), Is.False, "a suppressed shot deafened it");

            var atmos = entMan.System<AtmosphereSystem>();
            atmos.SetMapAtmosphere(map.MapUid, true, new GasMixture(Atmospherics.CellVolume));
            var unheard = new MobGunHeardEvent(shooter, shooter, false, map.GridCoords);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref unheard);
            Assert.That(entMan.HasComponent<DeafComponent>(avali), Is.False, "a shot in a vacuum deafened it");
            atmos.SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));

            var loud = new MobGunHeardEvent(shooter, shooter, false, map.GridCoords);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref loud);
            Assert.That(entMan.HasComponent<DeafComponent>(avali), Is.True, "a shot close by did not deafen it");
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGVigilActiveComponent>(avali), Is.False, "it still listens");
            Assert.That(vigils.TryStart((avali, entMan.GetComponent<WGVigilComponent>(avali))), Is.False, "it listens while deaf");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<DeafComponent>(avali), Is.False, "it stayed deaf");
            Assert.That(vigils.TryStart((avali, entMan.GetComponent<WGVigilComponent>(avali))), Is.True);
        });
        await pair.RunSeconds(2.5f);

        // A knockout deafens too, for as long as it lasts.
        await server.WaitAssertion(() =>
        {
            var loud = new MobGunHeardEvent(shooter, shooter, false, map.GridCoords);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref loud);
            Assert.That(entMan.HasComponent<DeafComponent>(avali), Is.True);
            Assert.That(entMan.System<RMCSizeStunSystem>().TryKnockOut(avali, TimeSpan.FromSeconds(10)), Is.True);
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
            Assert.That(entMan.HasComponent<DeafComponent>(avali), Is.True, "the end of its own deafness took the knockout's"));
        await pair.CleanReturnAsync();
    }
}
