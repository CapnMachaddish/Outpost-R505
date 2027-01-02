#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.Crossing;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Landings;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Physics;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>Landing zones: whoever comes from a planet meets the others who did, and it is another place after a restart.</summary>
[TestFixture]
public sealed class DenLandingTest
{
    private const string Merak = "WGDenLandingMerak";

    /// <summary>Where somebody lands and what lies around it has no gate to the hub. The way there is long, but there is one.</summary>
    [Test]
    public async Task TheHubIsFarFromALanding()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var proto = pair.Server.ProtoMan;
            var deep = proto.Index<WGGateTablePrototype>("WGGatesDeep").Choices;
            bool LeadsToHub(WGShardKindPrototype kind) => kind.Gates?.Marked != null;
            foreach (var landing in proto.EnumeratePrototypes<WGDenLandingPrototype>())
            {
                var kind = proto.Index(landing.Kind);
                Assert.That((LeadsToHub(kind), kind.Gates!.ToPeople, kind.Gates.Table.Id), Is.EqualTo((false, false, "WGGatesDeep")), landing.ID);
            }

            var near = deep.Where(choice => LeadsToHub(proto.Index(choice.Kind))).Sum(choice => choice.Weight) / deep.Sum(choice => choice.Weight);
            Assert.That(near, Is.InRange(0.05f, 0.25f), "four to twenty gates on average");
            Assert.That(deep.Select(choice => proto.Index(choice.Kind)).Where(kind => !LeadsToHub(kind)).All(kind => kind.Gates is { ToPeople: false, Table.Id: "WGGatesDeep" }), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EverybodyLandsInTheSamePlace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var landings = server.System<WGDenLandingSystem>();
        var minds = server.System<SharedMindSystem>();
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.SliceMs, 50f);
            cfg.SetCVar(WGShardCVars.HalfSize, 32);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            cfg.SetCVar(WGShardCVars.Enabled, true);
            cfg.SetCVar(WGDenCVars.HubForm, "WGHubTentCamp");
            cfg.SetCVar(WGDenCVars.HubFolk, nameof(WGHubFolk.PlayersOnly));
            cfg.SetCVar(WGDenCVars.Enabled, true);
        });
        await Until(() => shards is { Listed: true, Ready: true }, "zones can be made");

        var start = await pair.CreateTestMap();
        var one = server.PlayerMan.Sessions.Single();
        var other = await server.AddDummySession();
        EntityUid first = default;
        EntityUid second = default;
        EntityUid? MapOf(EntityUid uid) => ents.GetComponent<TransformComponent>(uid).MapUid;
        await server.WaitAssertion(() =>
        {
            first = ents.SpawnAtPosition("MobHuman", start.GridCoords);
            second = ents.SpawnAtPosition("MobHuman", start.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(one.UserId), first, ghostCheckOverride: true, createGhost: false);
            minds.TransferTo(minds.GetOrCreateMind(other.UserId), second, ghostCheckOverride: true, createGhost: false);
            Assert.That(landings.Send(one, Merak), Is.True);

            var body = other.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(other, null);
            Assert.That(landings.Send(other, Merak), Is.False, "without a body nobody goes");
            server.PlayerMan.SetAttachedEntity(other, body);
        });
        await Until(() => MapOf(first) != start.MapUid, "the first one is there");
        await server.WaitAssertion(() => Assert.That(landings.Send(other, Merak), Is.True));
        await Until(() => MapOf(second) != start.MapUid, "the second one is there");

        Guid place = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(MapOf(second), Is.EqualTo(MapOf(first)), "both are in one place");
            Assert.That(shards.TryGetShard(MapOf(first)!.Value, out var zone), Is.True);
            Assert.That(zone!.Kind.Id, Is.EqualTo("WGShardLandingMerak"));
            Assert.That(server.ProtoMan.Index(zone.Kind).Meet, Is.False, "no arch in Wolfden leads here");
            place = zone.Id;
            var at = ents.GetComponent<WGDenLandingComponent>(zone.Map!.Value).Arrival;
            Assert.That(server.System<TurfSystem>().IsTileBlocked(zone.Map!.Value, at, CollisionGroup.MobMask), Is.False, "nobody comes out in a rock");

            Assert.That(Dark(zone), Is.EqualTo(1), "one arch marks the place");
            var gates = ents.AllEntityQueryEnumerator<WGGateComponent, TransformComponent>();
            var ways = 0;
            while (gates.MoveNext(out _, out var xform))
            {
                ways += xform.MapUid == zone.Map ? 1 : 0;
            }

            Assert.That(ways, Is.EqualTo(3), "three ways on, and none to the hub");
            Assert.That(landings.Ready("WGDenLandingAsclepiu")?.Id, Is.Not.Null.And.Not.EqualTo(place), "each planet has its own");
        });
        await Until(() => shards.Shards.All(shard => !shard.Busy), "nothing is being made");

        // Whoever walks over from Merak on Wolfgate comes out here too. Whoever set out from here and never got there is back on the spot.
        await server.WaitAssertion(() =>
        {
            EntityCoordinates? Where(string planet, bool home)
            {
                var ev = new WGCrossingArrivalEvent(one, planet, home, first);
                ents.EventBus.RaiseEvent(EventSource.Local, ref ev);
                return ev.Where;
            }

            var map = MapOf(first)!.Value;
            var arrival = ents.GetComponent<WGDenLandingComponent>(map).Arrival;
            Assert.That(Where("WGSurfaceMerak", false), Is.EqualTo((EntityCoordinates?) new EntityCoordinates(map, arrival + new System.Numerics.Vector2(0.5f, 0.5f))));
            Assert.That(Where("WGSurfaceAsclepiu", false)?.EntityId, Is.Not.Null.And.Not.EqualTo(map));

            var spot = new MapCoordinates(5.5f, 6.5f, ents.GetComponent<TransformComponent>(first).MapID);
            var left = new WGCrossingLeavingEvent(first, spot);
            ents.EventBus.RaiseEvent(EventSource.Local, ref left);
            Assert.That(Where("WGSurfaceAsclepiu", true), Is.EqualTo((EntityCoordinates?) new EntityCoordinates(map, spot.Position)));
        });

        // It goes to disk while nobody is there. Whoever comes next finds the arch again.
        int Dark(WGShard zone)
        {
            var arches = ents.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            var dark = 0;
            while (arches.MoveNext(out _, out var meta, out var xform))
            {
                dark += xform.MapUid == zone.Map && meta.EntityPrototype?.ID == "WGGateArrival" ? 1 : 0;
            }

            return dark;
        }

        var back = shards.Shards.Single(shard => shard.Id == place);
        await server.WaitAssertion(() =>
        {
            foreach (var body in new[] { first, second })
            {
                server.System<SharedTransformSystem>().SetCoordinates(body, start.GridCoords);
            }

            Assert.That(shards.Store(back), Is.True);
        });
        await Until(() => back is { State: WGShardState.Stored, Busy: false }, "it is on disk");
        await server.WaitAssertion(() => Assert.That(landings.Send(one, Merak), Is.True));
        await Until(() => back.Map != null && MapOf(first) == back.Map, "the first one is there again");
        await server.WaitAssertion(() => Assert.That(landings.Send(other, Merak), Is.True));
        await Until(() => MapOf(second) == back.Map, "and the second");
        Assert.That(Dark(back), Is.EqualTo(1), "one arch, after a load as well");

        // After a restart there is another. Nobody is told that in so many words.
        await server.WaitPost(shards.Killed);
        await Until(() => shards is { Listed: true, Ready: true }, "the list is read");
        await server.WaitAssertion(() => Assert.That(landings.Ready(Merak)?.Id, Is.Not.Null.And.Not.EqualTo(place)));
        await Until(() => shards.Shards.All(shard => !shard.Busy), "it is made");

        await server.RemoveAllDummySessions();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
            shards.Shards.ToList().ForEach(shards.Delete);
        });
        await Until(() => shards.Shards.Count == 0, "the zones are deleted");
        await server.WaitPost(() =>
        {
            var bodies = new System.Collections.Generic.List<EntityUid>();
            var query = ents.AllEntityQueryEnumerator<HumanoidAppearanceComponent>();
            while (query.MoveNext(out var body, out _))
            {
                bodies.Add(body);
            }

            bodies.ForEach(body => ents.DeleteEntity(body));
        });
        await pair.CleanReturnAsync();

        async Task Until(Func<bool> done, string what)
        {
            for (var i = 0; i < 6000 && !done(); i++)
            {
                await pair.RunTicksSync(3);
            }

            Assert.That(done(), Is.True, $"Waited too long until {what}.");
        }
    }
}
