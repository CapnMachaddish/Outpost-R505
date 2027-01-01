#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid.Prototypes;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>
/// "A harpy keeps asphyxiating for no clear reason", with nitrogen, oxygen, carbon dioxide and 0.01 u of smoke in its
/// lungs. A lung metabolises three reagents a tick in random order and is emptied at the next exhale; harpy lungs
/// tick once a breath where a human's tick twice, so with a fourth gas a quarter of a harpy's breaths went unused.
/// Every species a player can pick stands two minutes in station air with a trace of carbon dioxide, with and without
/// a trace of smoke, and none of them takes suffocation damage.
/// </summary>
[TestFixture]
[TestOf(typeof(MetabolizerSystem))]
public sealed class WolfmedSmokyAirBreathingTest : WolfmedGameTest
{
    private const string Asphyxiation = "Asphyxiation";

    /// <summary>Moles of a trace gas in the map's cell: about 0.01 u of it in a breath, as the analyzer showed.</summary>
    private const float Trace = 0.06f;

    [TestCase(false, TestName = "StationAir")]
    [TestCase(true, TestName = "StationAirWithSmoke")]
    public async Task NoSpeciesSuffocatesTest(bool smoke)
    {
        var map = await CreateTestMap();
        var bodies = new List<(string Species, EntityUid Body)>();

        await Server.WaitAssertion(() =>
        {
            var air = WolfmedScenario.Air();
            air.AdjustMoles(Gas.CarbonDioxide, Trace);
            if (smoke)
                air.AdjustMoles(Gas.Smoke, Trace);
            SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(s => s.ID))
            {
                if (!species.RoundStart)
                    continue;

                var body = SEntMan.SpawnAttachedTo(species.Prototype, map.GridCoords);
                if (!SEntMan.HasComponent<WoundHostComponent>(body) || !SEntMan.HasComponent<RespiratorComponent>(body))
                {
                    SEntMan.DeleteEntity(body);
                    continue;
                }

                bodies.Add((species.ID, body));
            }
        });
        await RunSeconds(120);

        await Server.WaitAssertion(() =>
        {
            var suffocating = new List<string>();
            foreach (var (species, body) in bodies)
            {
                var asphyxiation = SEntMan.GetComponent<DamageableComponent>(body).Damage.DamageDict
                    .GetValueOrDefault(Asphyxiation);
                TestContext.Out.WriteLine($"{species}: suffocation {asphyxiation}, saturation " +
                                          $"{SEntMan.GetComponent<RespiratorComponent>(body).Saturation:F2}.");
                if (asphyxiation > FixedPoint2.Zero)
                    suffocating.Add($"{species} ({asphyxiation})");
            }

            Assert.Multiple(() =>
            {
                Assert.That(bodies.Select(b => b.Species), Does.Contain("Harpy").And.Contain("Human"));
                Assert.That(suffocating, Is.Empty, "species that suffocate standing in station air.");
            });
        });
    }
}
