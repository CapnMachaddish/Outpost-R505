#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Performance;
using Content.Server.Gravity;
using Content.Shared.Conveyor;
using Content.Shared.Gravity;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Trash a belt pushes against a directional window on its own tile, as in MMC Hokkaido's disposals, goes to sleep and
/// moves off again when the belt turns round. Such a window's centre is the tile's, so the belt never counts as blocked.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBeltJamSystem))]
public sealed class WGBeltJamTest
{
    private const string Item = "SheetSteel1";
    private const int Length = 6;

    [Test]
    public async Task ItemsJammedOnABeltSleepUntilFreed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var items = new List<EntityUid>();

        try
        {
            server.CfgMan.SetCVar(WGBeltJamCVars.Seconds, 0f);
            await server.WaitPost(() =>
            {
                var maps = server.System<SharedMapSystem>();
                for (var x = -1; x <= 1; x++)
                {
                    for (var y = 0; y <= Length; y++)
                    {
                        maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                    }
                }

                server.System<GravitySystem>().EnableGravity(grid, em.EnsureComponent<GravityComponent>(grid));

                // Unrotated, a belt runs south and a directional window stands on its tile's south edge.
                for (var y = 1; y < Length; y++)
                {
                    var belt = em.SpawnEntity("ConveyorBelt", At(grid, y));
                    server.System<SharedPowerReceiverSystem>().SetNeedsPower(belt, false);
                    var conveyor = em.GetComponent<ConveyorComponent>(belt);
                    conveyor.Powered = true;
                    conveyor.State = ConveyorState.Forward;
                }

                em.SpawnEntity("WindowReinforcedDirectional", At(grid, 1));
                for (var i = 0; i < 8; i++)
                {
                    items.Add(em.SpawnEntity(Item, new EntityCoordinates(grid, 0.4f + i * 0.03f, 3.2f + i * 0.04f)));
                }
            });
            await pair.RunSeconds(15);

            await server.WaitAssertion(() =>
            {
                Assert.That(items.TrueForAll(uid => em.HasComponent<ConveyedComponent>(uid)), "The items aren't on the belt.");
                Assert.That(Awake(em, items), Is.EqualTo(items.Count), "The items slept by themselves, so the test proves nothing.");
            });

            server.CfgMan.SetCVar(WGBeltJamCVars.Seconds, 4f);
            await pair.RunSeconds(12);
            var ends = new List<float>();
            await server.WaitAssertion(() =>
            {
                Assert.That(Awake(em, items), Is.Zero, "Items jammed at the end of a belt are still awake.");
                foreach (var uid in items)
                {
                    ends.Add(em.GetComponent<TransformComponent>(uid).LocalPosition.Y);
                }

                Assert.That(ends, Has.All.LessThan(2f), "The items didn't reach the window.");
            });

            // Turning the belt round wakes them and takes them away.
            await server.WaitPost(() =>
            {
                var query = em.EntityQueryEnumerator<ConveyorComponent>();
                while (query.MoveNext(out var uid, out var conveyor))
                {
                    conveyor.State = ConveyorState.Reverse;
                }

                // A signal would wake what's on the belt.
                foreach (var uid in items)
                {
                    server.System<SharedPhysicsSystem>().WakeBody(uid);
                }
            });
            await pair.RunSeconds(1);
            await server.WaitAssertion(() =>
            {
                for (var i = 0; i < items.Count; i++)
                {
                    var y = em.GetComponent<TransformComponent>(items[i]).LocalPosition.Y;
                    Assert.That(MathF.Abs(y - ends[i]), Is.GreaterThan(0.5f), "An item stayed jammed after the belt turned round.");
                }
            });
        }
        finally
        {
            server.CfgMan.SetCVar(WGBeltJamCVars.Seconds, WGBeltJamCVars.Seconds.DefaultValue);
        }

        await pair.CleanReturnAsync();
    }

    private static int Awake(IEntityManager em, List<EntityUid> items)
    {
        return items.FindAll(uid => em.GetComponent<PhysicsComponent>(uid).Awake).Count;
    }

    private static EntityCoordinates At(EntityUid grid, int y) => new(grid, new Vector2(0.5f, y + 0.5f));
}
