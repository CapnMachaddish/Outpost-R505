#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared.Climbing.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>Any boulder breaks into the rocks a forge is built from.</summary>
[TestFixture]
public sealed class DwarfBoulderRocksTest
{
    private const string Rock = "DesertStone";

    [Test]
    public async Task EveryBoulderHoldsRocks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var boulders = new List<string>();
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    // Climbable leaves out floor tiles, spawners and the asteroid boulders, which hold ore.
                    if (proto.Abstract
                        || !IsNamedBoulder(proto)
                        || !proto.TryComp<ClimbableComponent>(out _, factory)
                        || !proto.TryComp<DestructibleComponent>(out var destructible, factory))
                        continue;

                    boulders.Add(proto.ID);
                    var drops = destructible.Thresholds
                        .SelectMany(threshold => threshold.Behaviors)
                        .OfType<SpawnEntitiesBehavior>()
                        .Any(spawn => spawn.Spawn.TryGetValue(Rock, out var amount) && amount.Min >= 1);
                    Assert.That(drops, Is.True, $"{proto.ID} breaks into no rocks.");
                }
            });

            Assert.That(boulders, Does.Contain("FloraRockSolid"));
            Assert.That(boulders, Does.Contain("RMCBoulderWide"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABrokenBoulderLeavesRocksForAForge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid boulder = default;

        await server.WaitPost(() =>
        {
            boulder = server.EntMan.SpawnAtPosition("FloraRockSolid", map.GridCoords);
            var blow = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), FixedPoint2.New(200));
            server.System<DamageableSystem>().TryChangeDamage(boulder, blow, ignoreResistances: true);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.EntityExists(boulder), Is.False);

            var tags = server.System<TagSystem>();
            var rocks = 0;
            var query = server.EntMan.EntityQueryEnumerator<TagComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapID == map.MapId && tags.HasTag(uid, "RockMaterial"))
                    rocks++;
            }

            Assert.That(rocks, Is.InRange(2, 5));
        });

        await pair.CleanReturnAsync();
    }

    private static bool IsNamedBoulder(EntityPrototype proto)
    {
        return proto.ID.Contains("Boulder", StringComparison.OrdinalIgnoreCase)
               || proto.Name.Contains("boulder", StringComparison.OrdinalIgnoreCase);
    }
}
