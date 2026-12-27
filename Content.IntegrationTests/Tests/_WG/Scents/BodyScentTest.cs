#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.BioAugments;
using Content.Server._WG.RaceVulpkanin;
using Content.Server._WG.Scents;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Scents;
using Content.Shared.Atmos;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Scents;

/// <summary>Bodies smell of what got on them, to noses close enough and open, until it is washed off.</summary>
[TestFixture]
[TestOf(typeof(WGBodyScentSystem))]
public sealed class BodyScentTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: WGTestScentBody
  components:
  - type: WGBodyScent

- type: entity
  parent: MobReptilian
  id: WGTestScentReptilian
  components:
  - type: WGBodyScent
";

    private static async Task<EntityCoordinates> Air(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() => Fill(pair, map.MapUid));
        return new EntityCoordinates(map.MapUid, Vector2.Zero);
    }

    /// <summary>Gives a map breathable air.</summary>
    internal static void Fill(TestPair pair, EntityUid map)
    {
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.SetMoles(Gas.Oxygen, 22);
        air.SetMoles(Gas.Nitrogen, 82);
        pair.Server.System<AtmosphereSystem>().SetMapAtmosphere(map, false, air);
    }

    [Test]
    public async Task NotesComeAndGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var ent = server.EntMan;
        var at = await Air(pair);
        await server.WaitAssertion(() =>
        {
            var scents = server.System<WGBodyScentSystem>();
            var reactive = server.System<ReactiveSystem>();
            var body = ent.SpawnAttachedTo("WGTestScentBody", at);
            var human = ent.SpawnAttachedTo("MobHuman", at.Offset(new Vector2(1, 0)));
            var nose = ent.SpawnAttachedTo("MobVulpkanin", at.Offset(new Vector2(0, 1)));
            string[] Smelled(EntityUid by) => scents.Smell(by, body).Select(pair => pair.Note.ID).ToArray();

            Assert.That(Smelled(human), Is.Empty);
            reactive.DoEntityReaction(body, new Solution("Beer", 30), ReactionMethod.Ingestion);
            Assert.That(Smelled(human), Is.EqualTo(new[] { "WGScentAlcohol" }), "What is drunk is smelled by its flavor.");
            reactive.DoEntityReaction(body, new Solution("WeldingFuel", 20), ReactionMethod.Touch);
            Assert.That(Smelled(human).First(), Is.EqualTo("WGScentFuel"), "The strongest comes first.");

            var washed = new WGScentWashedEvent();
            ent.EventBus.RaiseLocalEvent(body, ref washed);
            Assert.That(Smelled(human), Is.Empty);

            var bled = new WGBloodLostEvent(3);
            ent.EventBus.RaiseLocalEvent(body, ref bled);
            Assert.That(Smelled(human), Is.Empty, "Too faint for most.");
            Assert.That(Smelled(nose), Is.EqualTo(new[] { "WGScentBlood" }));

            bled = new WGBloodLostEvent(10);
            ent.EventBus.RaiseLocalEvent(body, ref bled);
            Assert.That(Smelled(human), Is.EqualTo(new[] { "WGScentBlood" }));
            scents.Add(body, "WGScentJasmine", 0.7f);
            Assert.That(Smelled(human), Is.EqualTo(new[] { "WGScentJasmine" }), "Perfume covers it.");
            Assert.That(Smelled(nose), Is.EqualTo(new[] { "WGScentJasmine", "WGScentBlood" }), "A keen nose isn't fooled.");

            var text = server.System<ExamineSystemShared>().GetExamineText(body, human).ToString();
            Assert.That(text, Does.Contain("smells of jasmine."));

            server.System<SharedTransformSystem>().SetCoordinates(human, at.Offset(new Vector2(3, 0)));
            server.System<SharedTransformSystem>().SetCoordinates(nose, at.Offset(new Vector2(0, 3)));
            Assert.That(Smelled(human), Is.Empty, "Too far.");
            Assert.That(Smelled(nose), Is.Not.Empty);

            var lizard = ent.SpawnAttachedTo("WGTestScentReptilian", at);
            Assert.That(scents.Smell(nose, lizard).Single().Note.ID, Is.EqualTo("WGScentScales"));

            scents.Add(body, "WGScentSex", 1f);
            Assert.That(scents.Level(body, "WGScentSex"), Is.Zero, "Nobody without the opt-in smells of it.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MasksAndThinAirStopIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var ent = server.EntMan;
        var at = await Air(pair);
        await server.WaitAssertion(() =>
        {
            var scents = server.System<WGBodyScentSystem>();
            var body = ent.SpawnAttachedTo("WGTestScentBody", at);
            var human = ent.SpawnAttachedTo("MobHuman", at.Offset(new Vector2(1, 0)));
            scents.Add(body, "WGScentRose", 1f);
            Assert.That(scents.Smell(human, body), Is.Not.Empty);

            var inventory = server.System<InventorySystem>();
            var mask = ent.SpawnAttachedTo("ClothingMaskGas", at);
            Assert.That(inventory.TryEquip(human, mask, "mask", force: true), Is.True);
            Assert.That(scents.Smell(human, body), Is.Empty);
            Assert.That(inventory.TryUnequip(human, "mask", force: true), Is.True);
            Assert.That(scents.Smell(human, body), Is.Not.Empty);

            server.System<AtmosphereSystem>().SetMapAtmosphere(at.EntityId, true, GasMixture.SpaceGas);
            Assert.That(scents.Smell(human, body), Is.Empty, "Nothing to carry it.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PerfumeIsSprayedAndRunsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var ent = server.EntMan;
        var at = await Air(pair);
        EntityUid body = default, bottle = default;
        await server.WaitAssertion(() =>
        {
            body = ent.SpawnAttachedTo("WGTestScentBody", at);
            bottle = ent.SpawnAttachedTo("WGPerfumeCitrus", at);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(body, bottle), Is.True);
            ent.EventBus.RaiseLocalEvent(bottle, new UseInHandEvent(body));
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGBodyScentSystem>().Level(body, "WGScentCitrus"), Is.GreaterThan(0.6f));
            Assert.That(ent.GetComponent<WGPerfumeComponent>(bottle).Sprays, Is.EqualTo(19));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Two notes can't claim the same reagent, flavor or species, since only one would win.</summary>
    [Test]
    public async Task NotesDontOverlap()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var notes = pair.Server.ProtoMan.EnumeratePrototypes<WGScentNotePrototype>().ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(notes.SelectMany(note => note.Reagents), Is.Unique);
                Assert.That(notes.SelectMany(note => note.Flavors), Is.Unique);
                Assert.That(notes.SelectMany(note => note.Species), Is.Unique);
            });
        });
        await pair.CleanReturnAsync();
    }
}
