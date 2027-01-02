#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Shared._WG.Shards;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>Whatever planet is behind a gate, somebody who walks through it without any gear can live there.</summary>
[TestFixture]
public sealed class ShardWildTest
{
    private static readonly string[] Harm = { "Asphyxiation", "Heat", "Cold", "Radiation" };

    [Test]
    public async Task NobodyNeedsGearInTheWild()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var turf = server.System<TurfSystem>();
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.HalfSize, 32);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.Enabled, true);
        });
        await Until(() => shards is { Listed: true, Ready: true }, "zones can be made");

        var zones = new List<WGShard>();
        await server.WaitPost(() =>
        {
            var table = server.ProtoMan.Index<WGGateTablePrototype>("WGGatesWild");
            Assert.That(table.Choices, Has.Count.GreaterThan(4));
            zones.AddRange(table.Choices.Select(choice => shards.Create(choice.Kind, 4711)));
        });
        await Until(() => zones.All(zone => zone is { State: WGShardState.Awake, Busy: false }), "the zones are there");

        var people = new List<(WGShard Zone, EntityUid Body)>();
        await server.WaitAssertion(() =>
        {
            foreach (var zone in zones)
            {
                Assert.That(zone.Fault, Is.Null, $"{zone}");
                var map = zone.Map!.Value;
                var free = Enumerable.Range(-12, 24).SelectMany(x => Enumerable.Range(-12, 24).Select(y => new Vector2i(x, y)))
                    .Where(tile => !turf.IsTileBlocked(map, tile, CollisionGroup.MobMask)).ToList();
                Assert.That(free, Has.Count.GreaterThan(60), $"there is room to walk in {zone}");
                people.Add((zone, ents.SpawnAtPosition("MobHuman", new EntityCoordinates(map, free[free.Count / 2] + new Vector2(0.5f, 0.5f)))));
            }
        });

        // Three minutes: breath runs out in seconds, and a body takes the warmth of the air in about one.
        for (var i = 0; i < 18; i++)
        {
            // This is about the planets and not about what bites there.
            await server.WaitPost(() =>
            {
                var animals = new List<EntityUid>();
                var query = ents.AllEntityQueryEnumerator<MobStateComponent>();
                while (query.MoveNext(out var uid, out _))
                {
                    if (people.All(one => one.Body != uid))
                        animals.Add(uid);
                }

                animals.ForEach(animal => ents.DeleteEntity(animal));
            });
            await pair.RunTicksSync(300);
        }

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (zone, body) in people)
                {
                    Assert.That(ents.EntityExists(body) && server.System<MobStateSystem>().IsAlive(body), Is.True, $"somebody is alive in {zone}");
                    var hurt = ents.GetComponent<DamageableComponent>(body).Damage.DamageDict.Where(one => Harm.Contains(one.Key) && one.Value > 0).ToList();
                    Assert.That(hurt, Is.Empty, $"the air of {zone} does no harm");
                }
            });
        });

        await server.WaitPost(() => shards.Shards.ToList().ForEach(shards.Delete));
        await Until(() => shards.Shards.Count == 0, "the zones are deleted");
        await server.WaitPost(() =>
        {
            var bodies = new List<EntityUid>();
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
