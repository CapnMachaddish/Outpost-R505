using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Server.Symphony;
using Content.Shared._WG.Shards;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>A server that has too much to do holds new zones back, step by step, and lets go again.</summary>
[TestFixture]
[TestOf(typeof(WGShardLoadSystem))]
public sealed class ShardLoadTest
{
    private static readonly WGShardLoadLimit[] Limits = { new(20, 12), new(24, 8), new(28, 5), new(31, 3) };

    private static readonly CVarDef<float>[] Off =
    {
        WGShardCVars.NoHomesMs, WGShardCVars.NoWildMs, WGShardCVars.StoreSoonMs, WGShardCVars.QuietMs,
        WGShardCVars.NoHomesGb, WGShardCVars.NoWildGb, WGShardCVars.StoreSoonGb, WGShardCVars.QuietGb,
    };

    /// <summary>Takes all limits away, as a test must not depend on the computer it runs on.</summary>
    public static void NoLimits(IConfigurationManager cfg)
    {
        foreach (var limit in Off)
        {
            cfg.SetCVar(limit, 0f);
        }
    }

    [TestCase(5f, 50f, WGShardLoadStep.None)]
    [TestCase(20f, 50f, WGShardLoadStep.NoHomes)]
    [TestCase(25f, 50f, WGShardLoadStep.NoWild)]
    [TestCase(40f, 50f, WGShardLoadStep.Quiet)]
    [TestCase(5f, 7f, WGShardLoadStep.NoWild)]
    [TestCase(21f, 4f, WGShardLoadStep.StoreSoon)]
    [TestCase(5f, null, WGShardLoadStep.None)]
    public void TheWorseOfTwoCounts(float ms, float? free, WGShardLoadStep step)
    {
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.None, ms, free), Is.EqualTo(step));
    }

    [Test]
    public void AStepTakesMoreToEndThanToBegin()
    {
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.NoWild, 23, 50), Is.EqualTo(WGShardLoadStep.NoWild));
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.NoWild, 21, 50), Is.EqualTo(WGShardLoadStep.NoHomes));
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.NoWild, 5, 8.5f), Is.EqualTo(WGShardLoadStep.NoWild));
        Assert.That(WGShardLoadPlanner.Step(new WGShardLoadLimit[] { new(0, 0) }, WGShardLoadStep.NoHomes, 500, 0.1f), Is.EqualTo(WGShardLoadStep.None), "0 turns a limit off");
    }

    /// <summary>Every tick is made to take longer, and then no more.</summary>
    [Test]
    public async Task AStrainedServerMakesNoWildZones()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var load = server.System<WGShardLoadSystem>();
        await server.WaitPost(() =>
        {
            NoLimits(server.CfgMan);
            server.CfgMan.SetCVar(WGShardCVars.NoWildMs, 30f);
            server.CfgMan.SetCVar(WGShardCVars.LoadSeconds, 1f);
            server.CfgMan.SetCVar(WGShardCVars.LoadCalmSeconds, 1f);
            server.CfgMan.SetCVar(WGShardCVars.PracticeTrips, 0);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
        });
        await Until(pair, () => load.Step == WGShardLoadStep.None && load.TickMs < 15, "the server is calm");
        await server.WaitAssertion(() =>
        {
            Assert.That(load.MayMake("WGShardWild"), Is.True);
            Assert.That(load.Strain(500, TimeSpan.FromHours(2)), Is.EqualTo((WGShardLoadSystem.MostStrainMs, WGShardLoadSystem.LongestStrain)));
            load.Strain(45, TimeSpan.FromMinutes(5));
        });
        await Until(pair, () => load.Step == WGShardLoadStep.NoWild, "wild zones are held back");
        await server.WaitAssertion(() =>
        {
            Assert.That(load.MayMake("WGShardWild"), Is.False);
            Assert.That(load.MayMake("WGShardAsclepiu"), Is.True, "what no step holds back can be made");
            load.Strain(0, TimeSpan.Zero);
        });
        await Until(pair, () => load.Step == WGShardLoadStep.None, "nothing is held back any more");

        // The panel can ask for more, for as long as it keeps asking. By itself the server holds nothing back now, however slow it is.
        await server.WaitAssertion(() =>
        {
            NoLimits(server.CfgMan);
            load.Ask(WGShardLoadStep.StoreSoon);
            Assert.That(load.Step, Is.EqualTo(WGShardLoadStep.StoreSoon));
            Assert.That(load.Own, Is.EqualTo(WGShardLoadStep.None));
        });
        await pair.RunTicksSync(pair.SecondsToTicks((float) WGShardLoadSystem.AskedLasts.TotalSeconds + 2));
        Assert.That(load.Step, Is.EqualTo(WGShardLoadStep.None), "it has stopped asking");

        // Without zones there is nothing to hold back, and nothing of it is left when they are back.
        await server.WaitPost(() =>
        {
            load.Ask(WGShardLoadStep.Quiet);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
        });
        await pair.RunTicksSync(2);
        Assert.That(load.Step, Is.EqualTo(WGShardLoadStep.None), "zones are off");
        await server.WaitAssertion(() =>
        {
            load.Ask(WGShardLoadStep.Quiet);
            Assert.That((load.Step, load.Asked), Is.EqualTo((WGShardLoadStep.None, WGShardLoadStep.None)), "and asking changes nothing");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What the panel is told about a zone, and what it can do with one.</summary>
    [Test]
    public async Task ThePanelSeesZones()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var panel = server.System<SymphonyZonesSystem>();
        WGShard zone = default!;
        await server.WaitPost(() =>
        {
            NoLimits(server.CfgMan);
            server.CfgMan.SetCVar(CVars.GameAutoPauseEmpty, false);
            server.CfgMan.SetCVar(WGShardCVars.PracticeTrips, 0);
            server.CfgMan.SetCVar(WGShardCVars.HalfSize, 24);
            server.CfgMan.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
            zone = shards.Create("WGShardAsclepiu", 71);
        });
        await Until(pair, () => zone is { State: WGShardState.Awake, Busy: false }, "the zone is there");
        await server.WaitAssertion(() =>
        {
            var seen = panel.Snapshot();
            Assert.That(seen.Enabled && seen.Ready, Is.True);
            var entry = seen.Zones.Single();
            Assert.That(entry.Id, Is.EqualTo($"{zone.Id}"));
            Assert.That((entry.State, entry.People, entry.Files, entry.SavedAt), Is.EqualTo(("Awake", 0, 0, (DateTime?) null)));
            Assert.That(entry.Work["make"].Ticks, Is.GreaterThan(0));
            Assert.That(panel.Act("a test", Guid.NewGuid(), "store"), Is.Null, "there is no such zone");
            Assert.That(panel.Act("a test", zone.Id, "store"), Is.True);
        });
        await Until(pair, () => zone is { State: WGShardState.Stored, Busy: false }, "the zone is on disk");
        await server.WaitAssertion(() =>
        {
            var entry = panel.Snapshot().Zones.Single();
            Assert.That(entry.State, Is.EqualTo("Stored"));
            Assert.That(entry.SavedAt, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(5)));
            Assert.That(panel.Act("a test", zone.Id, "save"), Is.False, "it isn't awake");
            server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
            Assert.That(panel.Act("a test", zone.Id, "wake"), Is.False, "zones are off");
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
            shards.Delete(zone);
        });
        await Until(pair, () => shards.Shards.Count == 0, "the zone is deleted");
        await server.WaitPost(() => server.CfgMan.SetCVar(WGShardCVars.Enabled, false));
        await pair.CleanReturnAsync();
    }

    private static async Task Until(TestPair pair, Func<bool> done, string what)
    {
        for (var i = 0; i < 400; i++)
        {
            if (done())
                return;

            await pair.RunTicksSync(5);
        }

        Assert.Fail($"Waited too long until {what}.");
    }
}
