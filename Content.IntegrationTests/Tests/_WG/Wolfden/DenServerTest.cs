#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Homes;
using Content.Server._WG.Wolfden.Server;
using Content.Server.GameTicking;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.Humanoid;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>A round started with Wolfden's config file and preset.</summary>
[TestFixture]
public sealed class DenServerTest
{
    private const string File = "/ConfigPresets/_WG/Wolfden/wolfden.toml";

    /// <summary>Sets what the file says. As a file of defaults it would change nothing that the test pool has set itself.</summary>
    private static List<string> Apply(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var names = new List<string>();
        var group = string.Empty;
        using var file = new StreamReader(server.ResolveDependency<IResourceManager>().ContentFileRead(File));
        while (file.ReadLine() is { } line)
        {
            if (line.StartsWith('['))
            {
                group = line.Trim('[', ']', ' ');
                continue;
            }

            if (line.StartsWith('#') || line.Split('=', 2) is not [var key, var text])
                continue;

            var name = $"{group}.{key.Trim()}";
            Assert.That(server.CfgMan.IsCVarRegistered(name), Is.True, $"{name} is a setting of the game");
            server.CfgMan.SetCVar(name, CVarCommandUtil.ParseObject(server.CfgMan.GetCVarType(name), text.Trim().Trim('"')));
            names.Add(name);
        }

        return names;
    }

    /// <summary>Every setting in the file is one the game has, and has a value of its kind.</summary>
    [Test]
    public async Task TheFileNamesRealSettings()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            Assert.That(Apply(server), Has.Count.GreaterThan(20));
            Assert.That(server.CfgMan.GetCVar(WGDenCVars.Enabled), Is.True);
            Assert.That(server.CfgMan.GetCVar(WGShardCVars.Enabled), Is.True);

            // Before the server begins to practise with a zone, which the next test would pull from under it.
            server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Whoever readies up before there is a hub waits for it, and wakes up by its stone. With a home they wake up somewhere in
    /// town.
    /// </summary>
    [Test]
    public async Task PlayersWakeUpInTheHub()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var ents = server.EntMan;
        var ticker = server.System<GameTicker>();
        var den = server.System<WGDenSystem>();
        var shards = server.System<WGShardSystem>();
        await server.WaitPost(() =>
        {
            Apply(server);
            ShardLoadTest.NoLimits(server.CfgMan);
            server.CfgMan.SetCVar(WGShardCVars.PracticeTrips, 0);
            server.CfgMan.SetCVar(WGShardCVars.SliceMs, 50f);
            server.CfgMan.SetCVar(WGDenCVars.HubNumber, 4711);
            server.CfgMan.SetCVar(WGDenCVars.HubForm, "WGHubTentCamp");
        });
        ticker.ToggleReadyAll(true);
        await pair.WaitCommand("forcepreset WGWolfden");
        await pair.RunTicksSync(10);
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo("WGWolfden"));

        EntityUid? Body() => pair.Player!.AttachedEntity is { } at && ents.HasComponent<HumanoidAppearanceComponent>(at) ? at : null;
        for (var i = 0; i < 6000 && Body() == null; i++)
        {
            await pair.RunTicksSync(3);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(den.HubMap, Is.Not.Null);
            Assert.That(Body(), Is.Not.Null, "they have woken up");
            var xform = ents.GetComponent<TransformComponent>(Body()!.Value);
            Assert.That(xform.MapUid, Is.EqualTo(den.HubMap));
            Assert.That(xform.LocalPosition.Length(), Is.LessThan(9), "by the stone");

            // Somebody who has a home is no stranger any more.
            var rule = server.System<WGDenRuleSystem>();
            var user = pair.Player!.UserId;
            Assert.That(server.System<WGDenHomeSystem>().Settle(user), Is.Not.Null);
            var spots = Enumerable.Range(0, 20).Select(_ => rule.WakeSpot(user)!.Value.Position).ToList();
            Assert.That(spots.Count(spot => spot.Length() > 9), Is.GreaterThan(10), "they wake up all over town");
        });

        // While the hub is being saved nobody can wake up in it, so whoever joins waits for that moment.
        var hub = shards.Shards.Single(shard => shard.Map == den.HubMap);
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.SpawnsWait, Is.False);
            Assert.That(shards.Blink(hub), Is.True);
        });
        var waited = false;
        for (var i = 0; i < 6000 && (!waited || hub.Busy); i++)
        {
            await pair.RunTicksSync(1);
            Assert.That(shards.SpawnsWait, Is.EqualTo(den.HubMap == null));
            waited |= shards.SpawnsWait;
        }

        Assert.That((waited, shards.SpawnsWait), Is.EqualTo((true, false)));

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
            foreach (var shard in shards.Shards.ToList())
            {
                shards.Delete(shard);
            }
        });
        for (var i = 0; i < 6000 && shards.Shards.Count > 0; i++)
        {
            await pair.RunTicksSync(3);
        }

        Assert.That(shards.Shards, Is.Empty);
        await pair.CleanReturnAsync();
    }
}
