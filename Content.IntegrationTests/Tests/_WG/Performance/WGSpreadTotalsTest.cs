#nullable enable
using System;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.Detection;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Temperature.Systems;
using Content.Shared._Mono.Detection;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Systems whose one-second work is spread over the ticks of the second still give each entity one turn a second, so
/// what they deal, heal or add up over five seconds is what it was.
/// </summary>
[TestFixture]
[TestOf(typeof(BarotraumaSystem))]
[TestOf(typeof(TemperatureSystem))]
[TestOf(typeof(PainSystem))]
[TestOf(typeof(ThermalSignatureSystem))]
public sealed class WGSpreadTotalsTest
{
    private const int Seconds = 5;

    /// <summary>
    /// Exactly the ticks of so many turns. The pair's own count rounds up and adds a tick, which gives whoever is due on
    /// it one turn more.
    /// </summary>
    private static int Turns(TestPair pair, int seconds) => seconds * pair.Server.Timing.TickRate;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSpreadPressureTarget
  components:
  - type: Damageable
    damageContainer: Biological
  - type: Barotrauma
    damage:
      types:
        Blunt: 0.5

- type: entity
  id: WGSpreadHeatTarget
  components:
  - type: Damageable
    damageContainer: Biological
  - type: Temperature
    heatDamageThreshold: 325
    coldDamageThreshold: 0
    heatDamage:
      types:
        Heat: 1
";

    [Test]
    public async Task DamageLandsOnceASecond()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var temperature = server.System<TemperatureSystem>();
        EntityUid map = default;
        var targets = new EntityUid[6];
        var hits = new int[targets.Length];
        var last = new FixedPoint2[targets.Length];

        await server.WaitPost(() =>
        {
            map = server.System<SharedMapSystem>().CreateMap(out var mapId);
            for (var i = 0; i < targets.Length; i++)
            {
                targets[i] = entMan.Spawn(i % 2 == 0 ? "WGSpreadPressureTarget" : "WGSpreadHeatTarget",
                    new MapCoordinates(new Vector2(i * 5f, 0f), mapId));
            }
        });

        // Long enough for every target to have been filed under its tick.
        await Step(pair.SecondsToTicks(1) + 1);
        Array.Clear(hits);

        await Step(Turns(pair, Seconds));

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < targets.Length; i++)
                Assert.That(hits[i], Is.EqualTo(Seconds), $"{entMan.ToPrettyString(targets[i])} was hurt the wrong number of times.");

            entMan.DeleteEntity(map);
        });

        await pair.CleanReturnAsync();
        return;

        FixedPoint2 Total(EntityUid uid) => entMan.GetComponent<DamageableComponent>(uid).TotalDamage;

        // The heat targets change temperature every tick, as something in a fire does.
        async Task Step(int ticks)
        {
            for (var tick = 0; tick < ticks; tick++)
            {
                await server.WaitPost(() =>
                {
                    for (var i = 1; i < targets.Length; i += 2)
                        temperature.ForceChangeTemperature(targets[i], 600f);
                });
                await server.WaitRunTicks(1);
                await server.WaitPost(() =>
                {
                    for (var i = 0; i < targets.Length; i++)
                    {
                        var now = Total(targets[i]);
                        if (now > last[i])
                            hits[i]++;

                        last[i] = now;
                    }
                });
            }
        }
    }

    [Test]
    public async Task PainReliefWearsOffAtTheSameRate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid patient = default;
        PainComponent pain = default!;

        await server.WaitAssertion(() =>
        {
            patient = entMan.Spawn(null, MapCoordinates.Nullspace);
            pain = entMan.EnsureComponent<PainComponent>(patient);
            Assert.That(server.System<PainSystem>().SuppressPain((patient, pain), "WGSpreadTest", 30, TimeSpan.FromSeconds(30)));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1) + 1);
        var before = 0f;
        await server.WaitPost(() => before = pain.Suppression.Float());
        await server.WaitRunTicks(Turns(pair, Seconds));
        await server.WaitAssertion(() =>
        {
            Assert.That(before - pain.Suppression.Float(), Is.EqualTo(Seconds).Within(0.05f),
                "Relief that lasts 30 seconds should lose a thirtieth a second.");
            entMan.DeleteEntity(patient);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GridHeatIsNeverHalfCounted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sources = new ThermalSignatureComponent[4];
        EntityUid engine = default;
        ThermalSignatureComponent hull = default!;

        await server.WaitPost(() =>
        {
            hull = entMan.EnsureComponent<ThermalSignatureComponent>(map.Grid);
            for (var i = 0; i < sources.Length; i++)
            {
                var uid = entMan.SpawnAttachedTo(null, map.GridCoords);
                if (i == 0)
                    engine = uid;

                sources[i] = entMan.EnsureComponent<ThermalSignatureComponent>(uid);
                sources[i].StoredHeat = 100f;
                sources[i].HeatDissipation = 1f;
            }
        });

        // One second to file them all and one for a whole round of turns.
        await server.WaitRunTicks(pair.SecondsToTicks(2) + 1);
        for (var tick = 0; tick < pair.SecondsToTicks(2); tick++)
        {
            await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
                Assert.That(hull.TotalHeat, Is.EqualTo(100f * sources.Length).Within(0.1f), "The hull's heat was read part way through a round."));
        }

        // A signature gains heat for the four seconds since its last refresh, so eight seconds hold two refreshes.
        await server.WaitPost(() => entMan.EnsureComponent<PassiveThermalSignatureComponent>(engine).Signature = 10f);
        await server.WaitRunTicks(Turns(pair, 8));
        await server.WaitAssertion(() =>
        {
            Assert.That(sources[0].StoredHeat, Is.EqualTo(180f).Within(0.1f), "Eight seconds at 10 a second should add 80.");
            Assert.That(sources[0].TotalHeat, Is.EqualTo(sources[0].StoredHeat).Within(0.1f));
        });

        await pair.CleanReturnAsync();
    }
}
