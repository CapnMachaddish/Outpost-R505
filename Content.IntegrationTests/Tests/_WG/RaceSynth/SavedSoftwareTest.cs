#nullable enable
using System.Linq;
using Content.Server._WG.RaceSynth.Software;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>What a character has read in is saved with it, and stays when the character becomes another species.</summary>
[TestFixture]
[TestOf(typeof(WGSynthSoftwareSystem))]
public sealed class SavedSoftwareTest
{
    private const string Batch = "WGProgramBatch";

    [Test]
    public async Task LibraryOutlivesTheSpeciesTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var software = entMan.System<WGSynthSoftwareSystem>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var user = session.UserId;
        const int slot = 0;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        async Task Save(HumanoidCharacterProfile profile)
        {
            Task? saving = null;
            await server.WaitPost(() => saving = prefs.SetProfile(user, slot, profile));
            await PoolManager.WaitUntil(server, () => saving!.IsCompleted, maxTicks: 300);
        }

        EntityUid station = default;
        await server.WaitPost(() => station = entMan.SpawnAttachedTo(null, map.GridCoords));

        // Begins a shift as the saved character and gives back the programs in its head.
        async Task<Entity<WGSynthMemoryComponent>> Spawn(string prototype)
        {
            Entity<WGSynthMemoryComponent> body = default;
            await server.WaitPost(() =>
            {
                var mob = entMan.SpawnAttachedTo(prototype, map.GridCoords);
                var minds = entMan.System<SharedMindSystem>();
                minds.TransferTo(minds.GetOrCreateMind(user), mob);
                entMan.EventBus.RaiseLocalEvent(mob, new PlayerSpawnCompleteEvent(mob, session, null, false, true, 1, station, Stored()), true);
                body = (mob, entMan.GetComponent<WGSynthMemoryComponent>(mob));
            });
            return body;
        }

        bool Knows(Entity<WGSynthMemoryComponent> body) =>
            software.TryGetCore(body, out var core) && core.Comp.Library.Any(id => id.Id == Batch);

        await Save(HumanoidCharacterProfile.DefaultWithSpecies("Synth"));
        var synth = await Spawn("MobSynth");
        await server.WaitAssertion(() =>
        {
            Assert.That(Knows(synth), Is.False);
            Assert.That(software.Learn(synth, Batch), Is.True);
        });
        await PoolManager.WaitUntil(server, () => Stored().Flags.Contains(WGSynthSoftwareSystem.FlagPrefix + Batch), maxTicks: 300);

        foreach (var (species, prototype) in new[] { ("Protogen", "MobProtogen"), ("IPC", "MobIPC") })
        {
            await Save(Stored().WithSpecies(species));
            Assert.That(Stored().Species.Id, Is.EqualTo(species));
            var body = await Spawn(prototype);
            await server.WaitAssertion(() => Assert.That(Knows(body), Is.True, $"a {species} lost what the Synth knew."));
        }

        await pair.CleanReturnAsync();
    }
}
