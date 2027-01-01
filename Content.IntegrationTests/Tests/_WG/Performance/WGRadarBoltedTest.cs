#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Mono.Radar;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.Radar;
using Content.Shared._Mono.Radar;
using Content.Shared._WG.Performance;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameStates;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Blips bolted to a ship are held by the client and sent again only when they change. Whatever a radar asks for, the
/// client ends up with what a full answer to that radar would hold, and nothing from another radar.
/// </summary>
[TestFixture]
[TestOf(typeof(RadarBlipSystem))]
public sealed class WGRadarBoltedTest
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private readonly record struct Seen(NetEntity Uid, NetCoordinates At, Angle Rotation, BlipConfig Config, BlipConfig? OnGrid);

    [Test]
    public async Task HeldBlipsMatchAFullAnswer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var pvs = server.System<PvsOverrideSystem>();
        var before = server.CfgMan.GetCVar(WGRadarCVars.MaxRequestHz);
        var interval = server.CfgMan.GetCVar(WGRadarCVars.BoltedInterval);
        var map = await pair.CreateTestMap();

        EntityUid other = default, ourRadar = default, theirRadar = default, secret = default, plain = default, turned = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGRadarCVars.MaxRequestHz, 30f);
            server.CfgMan.SetCVar(WGRadarCVars.BoltedInterval, 0f);
            other = maps.CreateGridEntity(map.MapId).Owner;
            DrydockTest.SetFloor(pair, map.Grid, 5);
            DrydockTest.SetFloor(pair, other, 5);
            xforms.SetWorldPosition(other, new Vector2(200f, 0f));

            ourRadar = Radar(map.Grid);
            theirRadar = Radar(other);
            plain = Blip(map.Grid, new Vector2i(1, 1), Color.Red);
            turned = Blip(other, new Vector2i(1, 1), Color.Green);
            secret = Blip(other, new Vector2i(3, 1), Color.Blue);
            entMan.GetComponent<RadarBlipComponent>(secret).VisibleFromOtherGrids = false;
            foreach (var uid in new[] { map.Grid.Owner, other, ourRadar, theirRadar })
            {
                pvs.AddGlobalOverride(uid);
            }
        });
        await pair.RunTicksSync(10);

        var ours = await Check(ourRadar, "At first");
        Assert.That(ours, Does.Contain(Net(plain)).And.Contain(Net(turned)));
        Assert.That(ours, Does.Not.Contain(Net(secret)), "A blip meant for its own ship was sent to another.");

        Assert.That(await Check(theirRadar, "At the other radar"), Does.Contain(Net(secret)));
        Assert.That(await Check(ourRadar, "Back at the first radar"), Does.Not.Contain(Net(secret)),
            "The client kept a blip only the other radar may see.");

        await server.WaitPost(() => xforms.SetLocalRotation(turned, Angle.FromDegrees(90)));
        await Check(ourRadar, "After one turned");

        await server.WaitPost(() => entMan.GetComponent<RadarBlipComponent>(plain).Config.Color = Color.Yellow);
        await Check(ourRadar, "After one changed colour");

        await server.WaitPost(() => xforms.Unanchor(turned));
        Assert.That(await Check(ourRadar, "After one came loose"), Has.Exactly(1).EqualTo(Net(turned)));

        await server.WaitPost(() => entMan.GetComponent<RadarBlipComponent>(plain).Enabled = false);
        Assert.That(await Check(ourRadar, "After one was switched off"), Does.Not.Contain(Net(plain)));

        await server.WaitPost(() => entMan.GetComponent<RadarBlipComponent>(plain).Enabled = true);
        Assert.That(await Check(ourRadar, "After it was switched on"), Does.Contain(Net(plain)));

        await server.WaitPost(() => xforms.SetWorldPosition(other, new Vector2(9000f, 0f)));
        Assert.That(await Check(ourRadar, "After a ship left"), Is.EquivalentTo(new[] { Net(plain) }));

        // One that comes loose is sent as it moves, and the copy the client held goes in the same answer.
        EntityUid loosened = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGRadarCVars.BoltedInterval, 5f);
            loosened = Blip(map.Grid, new Vector2i(1, 3), Color.White);
        });
        Assert.That((await Ask(pair, Net(ourRadar), true)).Select(blip => blip.Uid), Does.Contain(Net(loosened)));
        await server.WaitPost(() => xforms.Unanchor(loosened));
        Assert.That((await Ask(pair, Net(ourRadar), false)).Select(blip => blip.Uid), Has.Exactly(1).EqualTo(Net(loosened)));
        await server.WaitPost(() => entMan.DeleteEntity(loosened));

        // With an interval, a client that holds nothing is still answered in full, and any other once it has passed.
        await server.WaitPost(() => server.CfgMan.SetCVar(WGRadarCVars.BoltedInterval, 5f));
        await Ask(pair, Net(ourRadar), true);
        await server.WaitPost(() => entMan.GetComponent<RadarBlipComponent>(plain).Enabled = false);
        Assert.That((await Ask(pair, Net(ourRadar), true)).Select(blip => blip.Uid), Does.Not.Contain(Net(plain)),
            "A client that asks for everything waits for no interval.");
        await pair.RunTicksSync(5 * server.Timing.TickRate + 1);
        await server.WaitPost(() => entMan.GetComponent<RadarBlipComponent>(plain).Enabled = true);
        Assert.That((await Ask(pair, Net(ourRadar), false)).Select(blip => blip.Uid), Does.Contain(Net(plain)),
            "The interval passed and the bolted blips were not looked at again.");

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(other);
            server.CfgMan.SetCVar(WGRadarCVars.MaxRequestHz, before);
            server.CfgMan.SetCVar(WGRadarCVars.BoltedInterval, interval);
        });
        await pair.CleanReturnAsync();

        EntityUid Radar(EntityUid grid)
        {
            var uid = entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, 2.5f, 2.5f));
            entMan.AddComponent<RadarConsoleComponent>(uid);
            return uid;
        }

        EntityUid Blip(EntityUid grid, Vector2i tile, Color color)
        {
            var uid = DrydockTest.SpawnAnchored(pair, grid, "WallSolid", tile);
            entMan.EnsureComponent<RadarBlipComponent>(uid).Config.Color = color;
            return uid;
        }

        NetEntity Net(EntityUid uid) => entMan.GetNetEntity(uid);

        // What the client has after an ordinary answer, which must be what it has after asking for everything.
        async Task<List<NetEntity>> Check(EntityUid radar, string when)
        {
            var held = await Ask(pair, Net(radar), false);
            var full = await Ask(pair, Net(radar), true);
            Assert.That(held, Is.EquivalentTo(full), $"{when}, the client holds something other than a full answer.");
            return held.Select(blip => blip.Uid).ToList();
        }
    }

    /// <summary>A bolted blip the server removed stays gone when the next answer says nothing about bolted blips.</summary>
    [Test]
    public async Task RemovedBoltedBlipsStayGone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var system = client.System<RadarBlipsSystem>();
            var grid = new NetEntity(900000);
            var first = new NetEntity(900001);
            var second = new NetEntity(900002);
            var kept = new NetEntity(900003);

            var answer = Answer();
            answer.WGFresh = true;
            answer.ConfigPalette.Add(new BlipConfig());
            foreach (var uid in new[] { first, second, kept })
            {
                answer.WGBolted.Add(new BlipNetData(uid, new NetCoordinates(grid, Vector2.Zero), Vector2.Zero, Angle.Zero, 0, null));
            }

            Call("WGTakeBlips", answer);
            Assert.That(Shown(), Is.EquivalentTo(new[] { first, second, kept }));

            Call("WGRemoveBlips", new WGBlipRemovalBatchEvent(new List<NetEntity> { first }));
            Call("WGTakeBlips", Answer());
            Assert.That(Shown(), Is.EquivalentTo(new[] { second, kept }), "A blip removed in a batch came back.");

            Call("RemoveBlip", new BlipRemovalEvent(second));
            Call("WGTakeBlips", Answer());
            Assert.That(Shown(), Is.EquivalentTo(new[] { kept }), "A blip removed by itself came back.");

            var empty = Answer();
            empty.WGFresh = true;
            Call("WGTakeBlips", empty);
            typeof(RadarBlipsSystem).GetField("_wgHoldsBolted", Hidden)!.SetValue(system, false);

            GiveBlipsEvent Answer() => new(new List<BlipConfig>(), new List<BlipNetData>(), new List<MissileVectorNetData>(), new List<HitscanNetData>());

            void Call(string method, object argument) =>
                typeof(RadarBlipsSystem).GetMethod(method, Hidden)!.Invoke(system, new[] { argument });

            List<NetEntity> Shown() =>
                ((List<BlipNetData>) typeof(RadarBlipsSystem).GetField("_blips", Hidden)!.GetValue(system)!).Select(blip => blip.Uid).ToList();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Asks as the client's radar would until an answer comes, and gives the blips it then has.</summary>
    private static async Task<List<Seen>> Ask(TestPair pair, NetEntity radar, bool everything)
    {
        // Lets answers to earlier requests in first.
        await pair.RunTicksSync(10);

        var client = pair.Client;
        var system = client.System<RadarBlipsSystem>();
        var updated = typeof(RadarBlipsSystem).GetField("_lastUpdatedTime", Hidden)!;
        var holds = typeof(RadarBlipsSystem).GetField("_wgHoldsBolted", Hidden)!;
        object? last = null;
        await client.WaitPost(() =>
        {
            last = updated.GetValue(system);
            if (everything)
                holds.SetValue(system, false);
        });

        // The server caps answers in real time, which a test runs well ahead of.
        for (var i = 0; i < 500 && Equals(updated.GetValue(system), last); i++)
        {
            await client.WaitPost(() => system.RequestBlips(client.EntMan.GetEntity(radar)));
            await pair.RunTicksSync(2);
        }

        var seen = new List<Seen>();
        await client.WaitAssertion(() =>
        {
            Assert.That(updated.GetValue(system), Is.Not.EqualTo(last), "The radar never got an answer.");
            var blips = (List<BlipNetData>) typeof(RadarBlipsSystem).GetField("_blips", Hidden)!.GetValue(system)!;
            var palette = (List<BlipConfig>) typeof(RadarBlipsSystem).GetField("_configPalette", Hidden)!.GetValue(system)!;
            foreach (var blip in blips)
            {
                seen.Add(new Seen(blip.Uid, blip.Position, blip.Rotation, palette[blip.ConfigIndex],
                    blip.OnGridConfigIndex is { } onGrid ? palette[onGrid] : null));
            }
        });

        return seen;
    }
}
