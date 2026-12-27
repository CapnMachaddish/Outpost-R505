#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.RaceHuman;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Synthetics;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Biotype;
using Content.Shared.Humanoid;
using Content.Shared.Implants;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Synthetics;

/// <summary>Every machine speaks the Encoded Audio Language, whatever it is built as, and flesh needs an implant for it.</summary>
[TestFixture]
[TestOf(typeof(WGMachineLanguageSystem))]
public sealed class WGMachineLanguageTest
{
    private const string Basic = "TauCetiBasic";
    private static readonly ProtoId<LanguagePrototype> Machine = "Machine";

    private static readonly string[] Machines =
    {
        "MobIPC", "MobSynth", "MobProtogen", "BorgChassisGeneric", "StationAiBrain", "PositronicBrain", "MMI",
        "OrganSynthBrain", "PersonalAI", "SyndicatePersonalAI", "PotatoAI", "MobMedibot", "MobCleanBot", "MobSupplyBot",
        "PassengerPDA", "VendingMachineCola",
    };

    [Test]
    public async Task EveryMachineSharesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var languages = entMan.System<LanguageSystem>();
            Assert.Multiple(() =>
            {
                foreach (var id in Machines)
                {
                    var machine = entMan.SpawnAttachedTo(id, map.GridCoords);
                    Assert.That(languages.CanSpeak(machine, Machine), Is.True, $"{id} doesn't speak it");
                    Assert.That(languages.CanUnderstand(machine, Machine), Is.True, $"{id} doesn't understand it");
                    Assert.That(languages.GetSpokenLanguages(machine), Is.Unique, $"{id} speaks a language twice");
                    Assert.That(languages.GetUnderstoodLanguages(machine), Is.Unique, $"{id} understands a language twice");
                    Assert.That(entMan.GetComponent<LanguageKnowledgeComponent>(machine).SpokenLanguages, Is.Unique, id);
                    Assert.That(languages.GetLanguage(machine).ID, Is.EqualTo(Basic), $"{id} no longer begins in the common tongue");

                    entMan.DeleteEntity(machine);
                }

                var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                Assert.That(languages.CanSpeak(human, Machine), Is.False);
                Assert.That(languages.CanUnderstand(human, Machine), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SyntheticBodiesLearnItAndFleshForgetsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var languages = entMan.System<LanguageSystem>();
            var cyborg = entMan.SpawnAttachedTo("BorgChassisGeneric", map.GridCoords);
            foreach (var (mob, species) in new[] { ("MobHuman", "Human"), ("MobReptilian", "Reptilian") })
            {
                var body = entMan.SpawnAttachedTo(mob, map.GridCoords);
                VacuumProof.Protect(entMan, body);
                var spoken = languages.GetSpokenLanguages(body).ToArray();
                var before = languages.GetLanguage(body).ID;

                Load(entMan, body, species, WGBiotype.Synthetic);
                Load(entMan, body, species, WGBiotype.Synthetic);
                languages.SetLanguage(cyborg, Machine);
                Assert.Multiple(() =>
                {
                    Assert.That(languages.CanUnderstand(body, languages.GetLanguage(cyborg).ID), Is.True, $"a synthetic {species} doesn't follow a cyborg");
                    Assert.That(languages.GetLanguage(body).ID, Is.EqualTo(before), $"a synthetic {species} begins in another language");
                    Assert.That(languages.GetSpokenLanguages(body), Is.EqualTo(spoken.Append(Machine)), $"a synthetic {species} lost a language or has one twice");
                });

                languages.SetLanguage(body, Machine);
                Assert.That(languages.CanUnderstand(cyborg, languages.GetLanguage(body).ID), Is.True, $"a cyborg doesn't follow a synthetic {species}");

                Load(entMan, body, species, WGBiotype.Organic);
                Assert.That(languages.GetSpokenLanguages(body), Is.EqualTo(spoken), $"a {species} made flesh again still speaks it");
                Assert.That(languages.CanUnderstand(body, Machine), Is.False, $"a {species} made flesh again still understands it");
            }

            var ipc = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            Load(entMan, ipc, "IPC", WGBiotype.Organic);
            Assert.That(languages.CanSpeak(ipc, Machine), Is.True, "an IPC of flesh lost its language");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheImplantTakesOnlyItsOwn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var languages = entMan.System<LanguageSystem>();
            var implants = entMan.System<SharedSubdermalImplantSystem>();
            foreach (var (mob, native) in new[] { ("MobHuman", false), ("MobIPC", true) })
            {
                var body = entMan.SpawnAttachedTo(mob, map.GridCoords);
                var implant = implants.AddImplant(body, "WGMachineTranslatorImplant");
                Assert.That(implant, Is.Not.Null);
                Assert.That(languages.CanSpeak(body, Machine), Is.True, $"the implant didn't teach {mob}");
                Assert.That(languages.GetSpokenLanguages(body), Is.Unique, mob);

                implants.ForceRemove(body, implant!.Value);
                Assert.That(languages.CanSpeak(body, Machine), Is.EqualTo(native), mob);
                Assert.That(languages.CanUnderstand(body, Machine), Is.EqualTo(native), mob);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static void Load(IEntityManager entMan, EntityUid body, string species, WGBiotype biotype)
    {
        entMan.System<SharedHumanoidAppearanceSystem>()
            .LoadProfile(body, HumanoidCharacterProfile.RandomWithSpecies(species).WithBiotype(biotype));
    }
}
