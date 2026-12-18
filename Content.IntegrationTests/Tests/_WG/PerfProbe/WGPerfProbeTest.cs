using System.Linq;
using System.Text.Json;
using Content.Server._WG.Dormancy;
using Content.Server._WG.PerfProbe;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.PerfProbe;

/// <summary>Checks the probe publishes seconds while the server runs, and its tables only once asked for.</summary>
[TestFixture]
[TestOf(typeof(WGPerfProbeSystem))]
public sealed class WGPerfProbeTest
{
    [Test]
    public async Task PublishesSecondsAndTables()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var probe = server.System<WGPerfProbeSystem>();
        var interval = server.CfgMan.GetCVar(WGPerfProbeCVars.DetailInterval);
        await server.WaitPost(() => server.CfgMan.SetCVar(WGPerfProbeCVars.DetailInterval, 0f));

        // A second is a real one, however fast the test ticks.
        var from = probe.Fast?.Latest ?? 0;
        for (var i = 0; i < 300 && (probe.Fast?.Latest ?? 0) < from + 2; i++)
        {
            await server.WaitRunTicks(1);
            await Task.Delay(20);
        }

        var fast = probe.Fast;
        Assert.That(fast, Is.Not.Null);
        Assert.That(fast.Latest, Is.GreaterThanOrEqualTo(from + 2), "No seconds were closed.");
        var second = fast.Seconds[^1];
        Assert.Multiple(() =>
        {
            Assert.That(second.Ticks, Is.GreaterThan(0));
            Assert.That(second.TickMax, Is.Not.Null, "The engine's tick timers were not read.");
            Assert.That(second.Bins.Sum(b => b[1]), Is.EqualTo(second.Ticks));
            Assert.That(second.Areas, Is.Not.Empty);
        });

        probe.Watch();
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            var detail = probe.Detail;
            Assert.That(detail, Is.Not.Null, "Nothing was built for someone looking.");
            var transforms = detail.Components.SingleOrDefault(c => c.Name == "Transform")?.Count ?? 0;
            Assert.That(transforms, Is.EqualTo(entMan.Count<TransformComponent>()));
            Assert.That(detail.Heap.ContainsKey("gen2"));

            // The endpoint sends these as JSON, which refuses NaN and infinities.
            Assert.DoesNotThrow(() => JsonSerializer.Serialize(detail));
            Assert.DoesNotThrow(() => JsonSerializer.Serialize(fast));
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(WGPerfProbeCVars.DetailInterval, interval));
        await pair.CleanReturnAsync();
    }

    /// <summary>The engine's timers are private fields, so an engine update that renames them has to fail here.</summary>
    [Test]
    public async Task EngineTimersAreFound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var watch = server.System<WGTickWatchSystem>();
        await server.WaitRunTicks(35);
        var stages = watch.Parts.Select(p => p.Stage).ToArray();
        Assert.That(stages, Does.Contain("EntitySystems"));
        Assert.That(stages, Does.Contain("GameState"));
        await pair.CleanReturnAsync();
    }
}
