#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server._WG.Dormancy;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.NPC;
using Content.Shared._WG.Wolfmed.CCVar;
using Robust.Shared.GameObjects;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Dormancy;

/// <summary>A well body off-planet with nobody near skips its upkeep, and anything that could change it ends that.</summary>
[TestFixture]
[TestOf(typeof(WGDormancySystem))]
public sealed class WellBodyTest
{
    /// <summary>Longest a body is watched. It has to be well for a second, and its air is read every four.</summary>
    private const int WatchTicks = 900;

    [Test]
    public async Task AWellBodyRestsUntilSomethingChanges()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var body = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WolfmedCVars.WellBodyRestSeconds, 1f);
            body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            new WolfmedScenario(entMan).KeepGrid(map.Grid);
        });

        Assert.That(await BecomesAsync(server, body, true), "A well body in good air never rested.");

        await server.WaitPost(() => entMan.EnsureComponent<ActiveNPCComponent>(body));
        Assert.That(await BecomesAsync(server, body, false), "A body whose NPC is awake went on resting.");
        await server.WaitPost(() => entMan.RemoveComponent<ActiveNPCComponent>(body));
        Assert.That(await BecomesAsync(server, body, true), "The body didn't rest again once its NPC slept.");

        await server.WaitPost(() =>
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedScenario.Nitrogen()));
        Assert.That(await BecomesAsync(server, body, false), "A body went on resting in air it can't breathe.");

        // Past the next look, where the air is the same as at the last, and past the rest that would follow it.
        Assert.That(await BecomesAsync(server, body, true, 300), Is.False, "A body rested again in air it can't breathe.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HarmfulAirThatHardlyDiffersWakesABody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var body = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WolfmedCVars.WellBodyRestSeconds, 1f);
            body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            new WolfmedScenario(entMan).KeepGrid(map.Grid);
        });

        Assert.That(await BecomesAsync(server, body, true), "A well body in good air never rested.");

        // Less of it than the air may drift by, so only the breath itself tells.
        await server.WaitPost(() =>
        {
            var air = WolfmedScenario.Air();
            air.AdjustMoles(Gas.Tritium, 1.5f);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });
        Assert.That(await BecomesAsync(server, body, false), "A body went on resting in harmful air.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HurtAndDruggedBodiesDoNotRest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var hurt = EntityUid.Invalid;
        var drugged = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WolfmedCVars.WellBodyRestSeconds, 1f);
            hurt = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            drugged = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            new WolfmedScenario(entMan).KeepGrid(map.Grid);
        });

        Assert.That(await BecomesAsync(server, hurt, true), "The body to be hurt never rested.");
        Assert.That(await BecomesAsync(server, drugged, true), "The body to be drugged never rested.");

        await server.WaitPost(() =>
        {
            var blunt = new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(20) } };
            server.System<DamageableSystem>().TryChangeDamage(hurt, blunt, ignoreResistances: true);
            server.System<BloodstreamSystem>().TryAddToChemicals(drugged, new Solution("Dylovene", FixedPoint2.New(20)));
        });

        // Both are read again at the next half-second refresh.
        await pair.RunTicksSync(40);
        await server.WaitAssertion(() =>
        {
            var dormancy = server.System<WGDormancySystem>();
            Assert.Multiple(() =>
            {
                Assert.That(dormancy.BodySleeps(hurt), Is.False, "A hurt body went on resting.");
                Assert.That(dormancy.BodySleeps(drugged), Is.False, "A body with a drug in its blood went on resting.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With the setting at 0 every body off-planet keeps running, as before.</summary>
    [Test]
    public async Task NothingRestsWithTheSettingOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var body = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WolfmedCVars.WellBodyRestSeconds, 0f);
            body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });

        // Longer than a body takes to rest with the setting at a second.
        await pair.RunTicksSync(300);
        await server.WaitAssertion(() =>
            Assert.That(server.System<WGDormancySystem>().BodySleeps(body), Is.False, "A body rested with the setting off."));

        await pair.CleanReturnAsync();
    }

    /// <summary>Waits for a body to rest or to wake; false if it never did.</summary>
    private static async Task<bool> BecomesAsync(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid body, bool rests,
        int ticks = WatchTicks)
    {
        for (var tick = 0; tick < ticks; tick += 5)
        {
            var now = !rests;
            await server.WaitPost(() => now = server.System<WGDormancySystem>().BodySleeps(body));
            if (now == rests)
                return true;

            await server.WaitRunTicks(5);
        }

        return false;
    }
}
