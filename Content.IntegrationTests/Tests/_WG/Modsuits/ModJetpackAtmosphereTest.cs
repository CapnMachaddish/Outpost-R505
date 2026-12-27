using System.Numerics;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Modsuits;

/// <summary>The ion jetpack module, lit in orbit, stays on over a hull there and cuts out once it carries its wearer into air.</summary>
[TestFixture]
public sealed class ModJetpackAtmosphereTest
{
    [Test]
    public async Task CutsOutOnAHullCarriedIntoAtmosphereTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var modSuit = entities.System<ModSuitSystem>();
        var transform = entities.System<SharedTransformSystem>();
        var wires = entities.System<SharedWiresSystem>();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        MapId orbit = default;
        await server.WaitPost(() => orbit = entities.GetComponent<TransformComponent>(layers[^1]).MapID);
        var hull = await BuildDebris(pair, orbit);
        EntityUid wearer = default, suit = default, module = default;

        ModSuitComponent Suit() => entities.GetComponent<ModSuitComponent>(suit);
        bool Lit() => entities.GetComponent<ModModuleComponent>(module).Active
                      && entities.HasComponent<ActiveJetpackComponent>(module)
                      && entities.HasComponent<JetpackUserComponent>(wearer);

        await server.WaitAssertion(() =>
        {
            var deck = new EntityCoordinates(hull, new Vector2(1.5f));
            wearer = entities.SpawnAttachedTo("MobHuman", deck);
            suit = entities.SpawnAttachedTo("ClothingModsuitStandardPowerCell", deck);
            module = entities.SpawnAttachedTo("ModsuitModuleJetpack", deck);
            Assert.That(entities.System<InventorySystem>().TryEquip(wearer, suit, "back", silent: true, force: true));
            var panel = entities.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, wearer));
            Assert.That(modSuit.TryInstallModule((suit, Suit()), module, wearer), "the module should install");
            Assert.That(wires.TogglePanel(suit, panel, false, wearer));
            Assert.That(modSuit.TryDeployPart((suit, Suit()), "outerClothing", wearer), "the chestplate should deploy");
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() => Assert.That(modSuit.TryStartActivation((suit, Suit()), wearer)));
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Suit().State, Is.EqualTo(ModSuitState.Active));

            // It won't light on a deck, so light it in open orbit and land.
            transform.SetCoordinates(wearer, new EntityCoordinates(layers[^1], new Vector2(20f)));
            Assert.That(modSuit.TryUseModule(module, wearer), "it should switch on in open orbit");
            transform.SetCoordinates(wearer, new EntityCoordinates(hull, new Vector2(1.5f)));
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Lit(), "it should stay on over a hull in orbit");
            transform.SetCoordinates(hull, new EntityCoordinates(layers[0], Vector2.Zero));
            Assert.That(entities.GetComponent<TransformComponent>(wearer).ParentUid, Is.EqualTo(hull), "the hull should carry its wearer");
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<ActiveJetpackComponent>(module), Is.False, "it should cut out in atmosphere");
            Assert.That(entities.HasComponent<JetpackUserComponent>(wearer), Is.False);
            Assert.That(entities.GetComponent<ModModuleComponent>(module).Active, Is.False, "and the module should switch off with it");
            Assert.That(Suit().State, Is.EqualTo(ModSuitState.Active), "the suit itself stays on");
            entities.DeleteEntity(wearer);
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
