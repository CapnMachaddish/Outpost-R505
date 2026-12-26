#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.Radar;
using Content.Shared._WG.Performance;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Blips bolted to a ship go wherever it goes, and are filed anew as soon as they come loose or are bolted down.</summary>
[TestFixture]
[TestOf(typeof(RadarBlipSystem))]
public sealed class WGRadarFixedTest
{
    [Test]
    public async Task BoltedBlipsFollowTheirShipAndTheirAnchor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var radar = server.System<RadarBlipSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var here = await pair.CreateTestMap();
        var away = await pair.CreateTestMap();
        var before = server.CfgMan.GetCVar(WGRadarCVars.BoltedInterval);
        var sources = new List<EntityUid>();
        EntityUid blip = default;

        await server.WaitPost(() =>
        {
            // Nothing is gone over again for the length of the test but what has to be.
            server.CfgMan.SetCVar(WGRadarCVars.BoltedInterval, 5f);
            sources.Add(entMan.Spawn(null, new MapCoordinates(Vector2.Zero, here.MapId)));
            DrydockTest.SetFloor(pair, away.Grid, 5);
            blip = DrydockTest.SpawnAnchored(pair, away.Grid, "WallSolid", new Vector2i(1, 1));
            entMan.EnsureComponent<RadarBlipComponent>(blip);
        });
        await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(Seen(), Does.Not.Contain(blip), "A blip was seen on another map.");

            xforms.SetCoordinates(away.Grid.Owner, new EntityCoordinates(here.MapUid, new Vector2(100f, 0f)));
            Assert.That(Seen(), Does.Contain(blip), "A ship that changed map came without its blips.");

            xforms.SetWorldPosition(away.Grid.Owner, new Vector2(50000f, 0f));
            Assert.That(Seen(), Does.Not.Contain(blip));
            xforms.SetWorldPosition(away.Grid.Owner, new Vector2(100f, 0f));
            Assert.That(Seen(), Does.Contain(blip), "A ship that jumped on its map lost its blips.");

            Assert.That(Seen(false), Does.Not.Contain(blip), "A bolted blip was gone over for an answer that leaves those out.");
            xforms.Unanchor(blip);
            Assert.That(Seen(false), Does.Contain(blip), "A blip that came loose waited for the next look at bolted ones.");
            Assert.That(Seen().Count(uid => uid == blip), Is.EqualTo(1), "A blip that came loose was filed twice.");

            xforms.AnchorEntity((blip, entMan.GetComponent<TransformComponent>(blip)));
            Assert.That(entMan.GetComponent<TransformComponent>(blip).Anchored);
            Assert.That(Seen(false), Does.Not.Contain(blip));
            Assert.That(Seen().Count(uid => uid == blip), Is.EqualTo(1));

            server.CfgMan.SetCVar(WGRadarCVars.BoltedInterval, before);
            entMan.DeleteEntity(away.Grid.Owner);
            entMan.DeleteEntity(sources[0]);
        });

        await pair.CleanReturnAsync();

        List<EntityUid> Seen(bool bolted = true) =>
            radar.WGBlipsInReach(here.MapId, sources, bolted).Select(seen => seen.Uid).ToList();
    }
}
