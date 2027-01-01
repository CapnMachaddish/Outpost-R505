using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Warcry;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Warcry;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Speech.Components;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Warcry;

/// <summary>A marine's warcry rallies the marines in earshot and nobody else, and a rallied marine has to rest.</summary>
public sealed class WGWarcryTest
{
    [Test]
    public async Task CryRalliesItsOwnSideInEarshot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var protos = server.ResolveDependency<IPrototypeManager>();
        var transform = entities.System<SharedTransformSystem>();
        var warcry = entities.System<WGWarcrySystem>();
        var rallied = entities.System<WGRalliedSystem>();
        var stamina = entities.System<StaminaSystem>();

        await server.WaitAssertion(() =>
        {
            var cry = protos.Index<WGWarcryPrototype>("WGWarcryTsf");
            var at = transform.ToMapCoordinates(map.GridCoords).Position;
            EntityUid Spawn(float x, string company)
            {
                var mob = entities.Spawn("MobHuman", new MapCoordinates(at + new Vector2(x, 0f), map.MapId));
                entities.EnsureComponent<CompanyComponent>(mob).CompanyName = company;
                return mob;
            }

            var crier = Spawn(0f, "TSF");
            var beside = Spawn(2f, "TSF");
            var vanguard = Spawn(-2f, "PDV");
            var far = Spawn(cry.Range + 20f, "TSF");

            Assert.That(warcry.Grant(crier), Is.True, "a marine was given no warcry.");
            Assert.That(entities.GetComponent<WGWarcryComponent>(crier).ActionEntity, Is.Not.Null, "the warcry came with no action.");
            Assert.That(warcry.Grant(vanguard), Is.False, "the Vanguard was given the marines' warcry.");

            Assert.That(warcry.Cry(crier, cry), Is.EqualTo(2), "the cry should move the crier and the marine beside them.");
            Assert.That(rallied.Enduring(crier), Is.True);
            Assert.That(rallied.Enduring(beside), Is.True);
            Assert.That(entities.HasComponent<WGRalliedComponent>(vanguard), Is.False, "the cry moved the Vanguard.");
            Assert.That(entities.HasComponent<WGRalliedComponent>(far), Is.False, "the cry carried past its range.");

            Assert.That(warcry.Cry(crier, cry), Is.Zero, "a marine answered a second cry while resting from the first.");

            stamina.TakeStaminaDamage(beside, 20f);
            stamina.TakeStaminaDamage(far, 20f);
            var eased = entities.GetComponent<StaminaComponent>(beside).StaminaDamage;
            var whole = entities.GetComponent<StaminaComponent>(far).StaminaDamage;
            Assert.That(eased, Is.LessThan(whole), "a rallied marine took stamina damage in full.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EachBodyCriesInItsOwnVoice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var protos = server.ResolveDependency<IPrototypeManager>();
        var warcry = entities.System<WGWarcrySystem>();
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            foreach (var cry in protos.EnumeratePrototypes<WGWarcryPrototype>())
            {
                foreach (var scream in cry.Voices.SelectMany(v => v.Screams))
                {
                    var exists = scream.StartsWith('/')
                        ? resources.ContentFileExists(scream)
                        : protos.HasIndex<SoundCollectionPrototype>(scream);
                    Assert.That(exists, Is.True, $"warcry {cry.ID} names a scream that does not exist: {scream}.");
                }
            }

            var tsf = protos.Index<WGWarcryPrototype>("WGWarcryTsf");
            string Collection(string mob)
            {
                var voice = warcry.Voice(entities.SpawnAttachedTo(mob, map.GridCoords), tsf);
                Assert.That(voice?.Sound, Is.TypeOf<SoundCollectionSpecifier>(), $"{mob} had no cry of the warcry's own.");
                return ((SoundCollectionSpecifier) voice!.Value.Sound).Collection.ToString();
            }

            Assert.That(Collection("MobHuman"), Is.EqualTo("WGWarcryMale"), "a human did not cry with the battle cries.");
            Assert.That(Collection("MobMoth"), Is.EqualTo("WGWarcryInsectMale"), "a moth did not cry with the insect voice.");
            Assert.That(Collection("MobReptilian"), Is.EqualTo("WGWarcryLizardMale"), "a lizard did not cry with the lizard voice.");

            // A scream the cry has no voice for is used as the cry itself, pitched down.
            var goat = entities.SpawnAttachedTo("MobGoat", map.GridCoords);
            var bleat = warcry.Voice(goat, tsf);
            var own = entities.GetComponent<VocalComponent>(goat).EmoteSounds!;
            Assert.That(bleat?.Sound, Is.SameAs(own.Sounds.GetValueOrDefault("Scream") ?? own.FallbackSound),
                "a body with no voice in the cry did not cry with its own scream.");
            Assert.That(bleat!.Value.Params.Pitch, Is.LessThan(1f), "a body's own scream was not pitched down for the cry.");
        });

        await pair.CleanReturnAsync();
    }
}
