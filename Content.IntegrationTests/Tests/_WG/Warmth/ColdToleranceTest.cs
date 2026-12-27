#nullable enable
using Content.Server._WG.Warmth;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Server.Traits;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Preferences;
using Content.Shared.Temperature;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Warmth;

/// <summary>Temperature Tolerance slows a body's cooling whatever its race, on top of fur.</summary>
[TestFixture]
[TestOf(typeof(WGColdToleranceSystem))]
public sealed class ColdToleranceTest
{
    [TestCase("Human", "MobHuman", 1f)]
    [TestCase("Felinid", "MobFelinid", 1f)]
    [TestCase("Vulpkanin", "MobVulpkanin", 0.6f)]
    [TestCase("WGCanine", "WGMobCanine", 0.6f)]
    [TestCase("Tajaran", "MobTajaran", 0.6f)]
    public async Task ToleranceSlowsCoolingOnly(string species, string prototype, float fur)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo(prototype, map.GridCoords);
            var temperature = entMan.GetComponent<TemperatureComponent>(mob);
            var normal = entMan.GetComponent<ThermalRegulatorComponent>(mob).NormalBodyTemperature;

            float Exchange(float at, float heat)
            {
                temperature.CurrentTemperature = at;
                var ev = new ModifyChangedTemperatureEvent(heat);
                entMan.EventBus.RaiseLocalEvent(mob, ev);
                return ev.TemperatureDelta;
            }

            Assert.That(Exchange(normal - 5f, -100f), Is.EqualTo(-100f * fur).Within(0.01f), "The body doesn't start as expected.");

            var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithTraitPreference("TemperatureTolerance", server.ProtoMan);
            entMan.System<TraitSystem>().WgApplyProfileTraits(mob, pair.Player!, profile);

            Assert.Multiple(() =>
            {
                Assert.That(Exchange(normal - 5f, -100f), Is.EqualTo(-60f * fur).Within(0.01f), "The trait doesn't slow the cooling.");
                Assert.That(Exchange(normal - 5f, 100f), Is.EqualTo(100f).Within(0.01f), "The trait changes how fast the body warms.");
                Assert.That(Exchange(normal + 5f, -100f), Is.EqualTo(-100f * fur).Within(0.01f), "The trait keeps an overheated body hot.");
                entMan.AddComponent<InsideCryoPodComponent>(mob);
                Assert.That(Exchange(normal - 5f, -100f), Is.EqualTo(-100f * fur).Within(0.01f), "The trait slows a cryo pod.");
            });
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }
}
