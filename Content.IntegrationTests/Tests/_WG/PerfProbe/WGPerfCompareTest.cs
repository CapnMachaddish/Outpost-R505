#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.PerfProbe;
using Content.Server.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.PerfProbe;

/// <summary>Checks that a comparison turns its setting on and off, puts it back, and leaves alone what it shouldn't touch.</summary>
[TestFixture]
[TestOf(typeof(WGPerfCompareSystem))]
public sealed class WGPerfCompareTest
{
    private const float Minutes = 0.05f;

    /// <summary>Three seconds are 90 ticks, give or take one at either end.</summary>
    private const int Ticks = 90;

    private static readonly string Setting = WGPerfProbeCVars.QuietStatusLog.Name;

    [Test]
    public async Task TurnsTheSettingOnAndOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var compare = server.System<WGPerfCompareSystem>();
        var mobState = server.System<MobStateSystem>();
        var map = await pair.CreateTestMap();
        EntityUid body = default;
        await server.WaitAssertion(() =>
        {
            body = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            server.EntMan.EnsureComponent<MobStateComponent>(body);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);

            server.CfgMan.SetCVar(Setting, false);
            Assert.That(compare.TryStart(Setting, Minutes, 2, out var problem), problem);
            Assert.That(compare.TryStart(Setting, Minutes, 2, out _), Is.False, "A second comparison started beside the first.");
        });

        var seen = new List<bool>();
        for (var tick = 0; tick < 2000 && compare.Running; tick++)
        {
            var on = server.CfgMan.GetCVar<bool>(Setting);
            if (seen.Count == 0 || seen[^1] != on)
            {
                seen.Add(on);

                // The player dies before the second window counts.
                if (on)
                    await server.WaitPost(() => mobState.ChangeMobState(body, MobState.Dead));
            }

            await pair.RunTicksSync(1);
        }

        Assert.That(compare.Running, Is.False, $"Still running: {string.Join(' ', compare.Lines)}");
        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.EqualTo(new[] { false, true }), "The setting changes once between two windows.");
            Assert.That(server.CfgMan.GetCVar<bool>(Setting), Is.False, "The setting goes back to what it was.");
            Assert.That(compare.Windows.Select(window => window.On), Is.EqualTo(new[] { false, true }));
            Assert.That(compare.Windows.Select(window => window.Ticks.Measured), Is.All.InRange(Ticks - 1, Ticks + 2), "Every tick of a window is timed.");
            Assert.That(compare.Windows.Select(window => window.Alive), Is.EqualTo(new[] { 1.0, 0.0 }), "Only people alive count.");
            Assert.That(compare.Windows.Select(window => window.Entities), Is.All.GreaterThan(0));
            Assert.That(compare.Lines, Has.Count.EqualTo(6), "The start, two windows, the end, the result and that one pair leaves growth in.");
            Assert.That(compare.Lines, Has.None.Contains("wg-perf-compare"), "Every line has its text.");
            Assert.That(compare.Lines, Has.None.Contains("{"), "Every text has its values.");
        });

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <param name="stop">Whether it is stopped before a tick could notice the change.</param>
    [Test]
    public async Task SomeoneElseHasTheLastWord([Values] bool stop)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var compare = server.System<WGPerfCompareSystem>();
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(Setting, false);
            Assert.That(compare.TryStart(Setting, Minutes, 2, out var problem), problem);
            server.CfgMan.SetCVar(Setting, true);
            if (stop)
                Assert.That(compare.Stop("wg-perf-compare-why-command"));
        });
        await server.WaitRunTicks(1);

        Assert.That(compare.Running, Is.False, "It goes on though the setting was changed by hand.");
        Assert.That(server.CfgMan.GetCVar<bool>(Setting), "It undid what was set by hand.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EndsWithTheRound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var compare = server.System<WGPerfCompareSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(compare.TryStart(Setting, Minutes, 2, out var problem), problem);
            server.System<GameTicker>().EndRound();
            Assert.That(compare.Running, Is.False, "It goes on after the round, until the next one.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesWhatItCantTurn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var compare = server.System<WGPerfCompareSystem>();
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(compare.CanCompare(WGPerfProbeCVars.RingSeconds.Name), Is.False, "A number can't be on or off.");
            Assert.That(compare.CanCompare(CVars.NetPVS.Name), Is.False, "Clients have this one too.");
            Assert.That(compare.CanCompare("wg.no_such_setting"), Is.False);
            Assert.That(compare.TryStart(Setting, 0f, 2, out _), Is.False, "A window needs a length.");
            Assert.That(compare.TryStart(Setting, float.NaN, 2, out _), Is.False, "A window needs a length.");
            Assert.That(compare.TryStart(Setting, Minutes, 1, out _), Is.False, "One window compares nothing.");
            Assert.That(compare.Running, Is.False);
        }));

        await pair.CleanReturnAsync();
    }
}
