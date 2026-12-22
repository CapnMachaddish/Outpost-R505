using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Performance;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.Lathe;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Lathe;
using Content.Shared.Research.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Regressions for the 2026-12-22 reports about ships and the machines on them.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1222ShipsTest
{
    // A lathe with the hyper-convection kit's heat, on a print that outlasts the test.
    [TestPrototypes]
    private const string Prototypes = @"
- type: latheRecipe
  id: WGFeedback1222Recipe
  result: CapacitorEconomy1
  completetime: 600

- type: latheRecipePack
  id: WGFeedback1222Pack
  recipes:
  - WGFeedback1222Recipe

- type: entity
  id: WGFeedback1222Lathe
  components:
  - type: ApcPowerReceiver
  - type: Lathe
    staticPacks:
    - WGFeedback1222Pack
  - type: LatheHeatProducing
    temperatureCap: 373.15
";

    /// <summary>A hyper-convection lathe warms the whole room, not only the tiles beside it (report 2598).</summary>
    [Test]
    public async Task HotLatheWarmsTheWholeRoom()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var room = await WGAtmosIdleTest.BuildRoom(pair, "WGFeedback1222Lathe");

        await server.WaitAssertion(() =>
        {
            var lathes = server.System<LatheSystem>();
            var lathe = server.EntMan.GetComponent<LatheComponent>(room.Device);
            Assert.That(lathes.TryAddToQueue(room.Device, server.ProtoMan.Index<LatheRecipePrototype>("WGFeedback1222Recipe"), 1, lathe), Is.True);
            Assert.That(lathes.TryStartProducing(room.Device, lathe), Is.True, "Precondition: the lathe is printing.");
        });

        await pair.RunSeconds(60);
        await server.WaitAssertion(() =>
        {
            var corner = server.System<AtmosphereSystem>().GetTileMixture(room.Grid, null, new Vector2i(1, 1))!;
            Assert.That(corner.Temperature, Is.GreaterThan(Atmospherics.T20C + 5f), "The lathe's heat never reached the corner of the room.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An upgraded portable scrubber fills to its own limit instead of stopping at a pipe scrubber's (report 2511).</summary>
    [Test]
    public async Task UpgradedScrubberFillsPastThePipeLimit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var scrubber = server.System<GasVentScrubberSystem>();
            var filter = new HashSet<Gas> { Gas.CarbonDioxide };
            var tile = new GasMixture(2500f) { Temperature = Atmospherics.T20C };
            tile.AdjustMoles(Gas.CarbonDioxide, 100f);
            var tank = new GasMixture(1000f) { Temperature = Atmospherics.T20C };
            tank.AdjustMoles(Gas.CarbonDioxide, 6000f * tank.Volume / (Atmospherics.R * tank.Temperature));

            Assert.That(scrubber.Scrub(1f, 800f, ScrubberPumpDirection.Scrubbing, filter, tile, tank), Is.False,
                "A pipe scrubber should stop at 50 atmospheres.");
            Assert.That(scrubber.Scrub(1f, 800f, ScrubberPumpDirection.Scrubbing, filter, tile, tank, 8437.5f), Is.True,
                "A tier 4 portable scrubber should keep filling to its own limit.");
        });

        await pair.CleanReturnAsync();
    }
}
