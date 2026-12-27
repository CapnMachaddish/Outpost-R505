#nullable enable
using Content.Shared._WG.Guidebook.Markdown;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Content.Client._WG.Wolfmed.Overlays;
using Content.Client.Explosion;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.EntityEffects.Effects;
using Content.Shared._WG.Avali.Feathers;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Explosion.Components;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.VendingMachines;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Player reports from the night 2026-12-18 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1218NightTest
{
    /// <summary>Report 2444: a modsuit's jetpack module doesn't fly by itself, as a jetpack does.</summary>
    [TestCase("ModsuitModuleJetpack", false)]
    [TestCase("JetpackBlueFilled", true)]
    public async Task OnlyJetpacksFlyInHand(string pack, bool flies)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = em.Spawn("MobHuman", new MapCoordinates(new Vector2(200f, 200f), map.MapId));
            var held = em.Spawn(pack, new MapCoordinates(new Vector2(200f, 200f), map.MapId));
            Assert.That(server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(user, held), Is.True);

            em.EventBus.RaiseLocalEvent(held, new ToggleJetpackEvent { Performer = user });
            Assert.That(em.HasComponent<ActiveJetpackComponent>(held), Is.EqualTo(flies));
            em.DeleteEntity(user);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2452: the view stops swaying once a poisoned body is back on its feet.</summary>
    [TestCase(WolfmedConsciousness.Up, false, false)]
    [TestCase(WolfmedConsciousness.Up, true, true)]
    [TestCase(WolfmedConsciousness.Downed, false, true)]
    [TestCase(WolfmedConsciousness.Unconscious, false, true)]
    public void StandingBodiesDoNotSway(WolfmedConsciousness state, bool arrest, bool sways)
    {
        Assert.That(WolfmedDyingEffectsSystem.Sways(state, arrest), Is.EqualTo(sways));
    }

    /// <summary>Report 2456: a Wolfgate item has a name, not the "item" every item falls back on, and a variant has its parent's.</summary>
    [Test]
    public async Task ItemsHaveNames()
    {
        await using var pair = await PoolManager.GetServerClient();
        var protos = pair.Server.ProtoMan;
        await pair.Server.WaitAssertion(() =>
        {
            // The plow is a part for trying out vehicles, which no player gets.
            var nameless = protos.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && !pair.IsTestPrototype(p) && p.ID.StartsWith("WG") && p.ID != "WGVehicleTestPlow" && p.Name == "item")
                .Select(p => p.ID);
            Assert.That(nameless, Is.Empty, "Items with no name of their own.");

            foreach (var (variant, parent) in new[]
                     {
                         ("WGNeurowareStickIdleCopy", "WGNeurowareStickIdle"), ("WGCrackRockCut", "WGCrackRock"),
                         ("WGKitArmorUL6", "WGRMCArmorUL6"),
                     })
            {
                Assert.That(protos.Index<EntityPrototype>(variant).Name, Is.EqualTo(protos.Index<EntityPrototype>(parent).Name), variant);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2454: an explosion's light goes with it, whichever of its components the engine removes first.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ExplosionLightsGoOut(bool texturesFirst)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var map = await pair.CreateTestMap();
        await pair.RunTicksSync(5);
        var client = pair.Client;
        var em = client.EntMan;
        EntityUid blast = default;

        int Lights()
        {
            var count = 0;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var meta))
            {
                if (meta.EntityPrototype?.ID == "ExplosionLight" && meta.EntityLifeStage < EntityLifeStage.Terminating)
                    count++;
            }

            return count;
        }

        await client.WaitAssertion(() =>
        {
            blast = em.Spawn(null, MapCoordinates.Nullspace);
            var visuals = em.ComponentFactory.GetComponent<ExplosionVisualsComponent>();
            visuals.Epicenter = map.MapCoords;
            visuals.ExplosionType = "Default";
            visuals.Intensity = new List<float> { 1f, 1f };
            em.AddComponent(blast, visuals);
            Assert.That(Lights(), Is.EqualTo(1), "Precondition: the explosion lights up.");

            if (texturesFirst)
                em.RemoveComponent<ExplosionVisualsTexturesComponent>(blast);
            em.DeleteEntity(blast);
        });
        await pair.RunTicksSync(2);
        await client.WaitAssertion(() => Assert.That(Lights(), Is.Zero, "The explosion's light stayed on."));

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2327: a drink that makes a drug doesn't make it far faster than the blood clears it.</summary>
    [Test]
    public async Task DrinksDoNotPileUpDrugs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var intoxication = server.System<WGIntoxicationSystem>();
            var found = 0;
            Assert.Multiple(() =>
            {
                foreach (var drink in protos.EnumeratePrototypes<ReagentPrototype>())
                {
                    if (drink.Metabolisms == null)
                        continue;

                    foreach (var made in drink.Metabolisms.SelectMany(entry => entry.Value.Effects).OfType<AdjustReagent>())
                    {
                        if (made.Amount <= 0 || made.Reagent is not { } drug || intoxication.Doses(drug).Count == 0)
                            continue;

                        found++;
                        var clears = protos.Index<ReagentPrototype>(drug).Metabolisms!.Min(entry => entry.Value.MetabolismRate.Float());
                        // The margin is for rounding: amounts go in hundredths.
                        Assert.That(made.Amount.Float(), Is.LessThan(clears * 5f + 0.001f), $"{drink.ID} piles up {drug}.");
                    }
                }
            });
            Assert.That(found, Is.GreaterThan(0), "No drink makes a drug, so this checks nothing.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2451: a feather that was saved has its donor's colour when it is loaded again.</summary>
    [Test]
    public async Task SavedFeatherKeepsItsColour()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            // As a load does it: the saved fields are there before the feather starts.
            var feather = em.CreateEntityUninitialized("AvaliFeather", MapCoordinates.Nullspace);
            em.GetComponent<FeatherComponent>(feather).Color = Color.Teal;
            em.InitializeAndStartEntity(feather);

            Assert.That(server.System<SharedAppearanceSystem>().TryGetData<Color>(feather, FeatherVisuals.FeatherColor, out var color), Is.True);
            Assert.That(color, Is.EqualTo(Color.Teal));
            em.DeleteEntity(feather);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Reports 2449, 2450: the EVA tank dispenser doesn't run out, and the uniform printer links to a silo.</summary>
    [Test]
    public async Task TankDispenserAndUniformPrinter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var tanks = server.ProtoMan.Index<VendingMachineInventoryPrototype>("TankDispenserEVAInventory").StartingInventory;
            Assert.That(tanks, Is.Not.Empty);
            // Plasma for plasma lungs is limited on purpose, as it burns and sells.
            Assert.That(tanks.Where(tank => tank.Key != "WGDoubleEmergencyPlasmaTankFilled").Select(tank => tank.Value), Is.All.EqualTo(uint.MaxValue));
            Assert.That(server.ProtoMan.Index<EntityPrototype>("UniformPrinter").TryComp<OreSiloClientComponent>(out _, server.EntMan.ComponentFactory), Is.True);
        }));

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2448: a guide page that closes a tag it never opened throws each frame it is shown.</summary>
    [Test]
    public async Task GuidePagesCloseOnlyTagsTheyOpened()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();
        // Backslashes are read in pairs, so only an odd run of them before an opener escapes it. The page parser takes
        // its own escapes out of a paragraph first; rich text then reads what is left the same way.
        const string unescaped = @"(?<=(?<!\\)(?:\\\\)*)";
        var pageEscape = new Regex(@"\\([<>\\\-="" nt])");
        var tag = new Regex(unescaped + @"\[(/?)(color|bold|italic|bolditalic|head|font|mono)\b([^\]]*)\]");

        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var pages = resources.ContentFindFiles("/ServerInfo").Where(path => path.Extension is "xml" or "md").ToList();
            Assert.That(pages, Is.Not.Empty);
            foreach (var page in pages)
            {
                var text = Regex.Replace(WGGuidePageSource.Read(resources, page), unescaped + "<!--.*?-->", string.Empty, RegexOptions.Singleline);
                foreach (var paragraph in Regex.Split(text, @"\n\s*\n|" + unescaped + @"<[^>]+>|\n\s*- "))
                {
                    var open = new Dictionary<string, int>();
                    foreach (Match match in tag.Matches(pageEscape.Replace(paragraph, "$1")))
                    {
                        if (match.Groups[3].Value.TrimEnd().EndsWith('/'))
                            continue;

                        var name = match.Groups[2].Value;
                        open[name] = open.GetValueOrDefault(name) + (match.Groups[1].Length > 0 ? -1 : 1);
                        Assert.That(open[name], Is.GreaterThanOrEqualTo(0), $"{page} closes [{name}] too often in: {paragraph.Trim()}");
                    }
                }
            }
        }));

        await pair.CleanReturnAsync();
    }
}
