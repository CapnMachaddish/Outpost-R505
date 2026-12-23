#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.RaceVulpkanin;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceVulpkanin;
using Content.Server._WG.BioAugments;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Damage.Systems;
using Content.Server.Forensics;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.RMCCore.Stealth;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Eye;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Stealth.Components;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceVulpkanin;

/// <summary>
/// A scent taken from an item shows its holder's trail to the tracker alone, close by and for a while. A wash,
/// a sealed suit, a cloak and being unseen all leave nothing to follow. A trail stays within its size, and never shows
/// where its owner stands still.
/// </summary>
[TestFixture]
[TestOf(typeof(WGScentTrailSystem))]
public sealed class VulpkaninScentTest
{
    private const string Item = "Crowbar";
    private const string TestTracker = "WGTestScentTracker";
    private const int Length = 35;
    private const int Width = 20;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestScentTracker
  parent: MobVulpkanin
  components:
  - type: WGScentTracker
    trackFor: 6
";

    /// <summary>The tracker sees the holder's steps within four tiles, on its own client, and not the ones past them.</summary>
    [Test]
    public async Task TrailShowsCloseByAndEnds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Setup(pair);

        await server.WaitAssertion(() =>
        {
            var hands = server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(scene.Quarry, scene.Item), Is.True);
            Assert.That(hands.TryDrop(scene.Quarry, scene.Item, checkActionBlocker: false), Is.True);
            Walk(entMan, scene.Quarry, Length, 1);
        });
        await pair.RunSeconds((float) WGScentTrailSystem.Settle.TotalSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var tracker = entMan.GetComponent<WGScentTrackerComponent>(scene.Tracker);
            Assert.That(server.System<WGScentTrackingSystem>().StartTaking((scene.Tracker, tracker), scene.Item), Is.True);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var tracker = entMan.GetComponent<WGScentTrackerComponent>(scene.Tracker);
            var at = entMan.GetComponent<TransformComponent>(scene.Tracker).LocalPosition;
            Assert.Multiple(() =>
            {
                Assert.That(tracker.Scent, Is.Not.Null, "The scent wasn't taken.");
                Assert.That(tracker.Sent, Is.Not.Empty, "The trail didn't show.");
                Assert.That(tracker.Sent.All(wisp => (wisp.Position - at).Length() <= WGScentTrackingSystem.SightRange + 1.5f), Is.True);
            });
        });
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.System<WGNoseWispSystem>().Groups.ContainsKey(WGWispKind.Trail), Is.True));

        await pair.RunSeconds(7f);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<WGScentTrackerComponent>(scene.Tracker).Scent, Is.Null, "The scent never faded."));
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.System<WGNoseWispSystem>().Groups.ContainsKey(WGWispKind.Trail), Is.False));

        await pair.CleanReturnAsync();
    }

    /// <summary>After a wash a body smells of someone else, so its old item and its old trail lead to where it washed.</summary>
    [Test]
    public async Task WashEndsTheTrail()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Setup(pair);

        await server.WaitAssertion(() =>
        {
            var trails = server.System<WGScentTrailSystem>();
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(scene.Quarry, scene.Item), Is.True);
            Walk(entMan, scene.Quarry, 10, 1);
            var before = trails.ItemScent(scene.Item, scene.Tracker);
            Assert.That(before, Is.Not.Null.And.EqualTo(trails.BodyScent(scene.Quarry)));
            var marks = trails.CountMarks(before!.Value);
            Assert.That(marks, Is.GreaterThan(5));

            var washed = new WGScentWashedEvent();
            entMan.EventBus.RaiseLocalEvent(scene.Quarry, ref washed);
            Walk(entMan, scene.Quarry, 10, 2);
            Assert.Multiple(() =>
            {
                Assert.That(trails.BodyScent(scene.Quarry), Is.Not.EqualTo(before));
                Assert.That(trails.ItemScent(scene.Item, scene.Tracker), Is.EqualTo(before));
                Assert.That(trails.CountMarks(before.Value), Is.EqualTo(marks), "The old trail went on after the wash.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone who walks somewhere and stays there shows up to the last tile they left, even while bleeding.</summary>
    [Test]
    public async Task StandingStillShowsNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Setup(pair);

        await server.WaitPost(() =>
        {
            Walk(entMan, scene.Quarry, 4, 1);
            var bled = new WGBloodLostEvent(5);
            entMan.EventBus.RaiseLocalEvent(scene.Quarry, ref bled);
        });
        await pair.RunSeconds((float) WGScentTrailSystem.Settle.TotalSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var trails = server.System<WGScentTrailSystem>();
            var xform = entMan.GetComponent<TransformComponent>(scene.Quarry);
            var wisps = new List<WGWisp>();
            trails.GetWisps(trails.BodyScent(scene.Quarry)!.Value, xform.GridUid!.Value, xform.LocalPosition, 4, wisps);
            var here = xform.LocalPosition.Floored();
            Assert.Multiple(() =>
            {
                Assert.That(wisps.Any(wisp => wisp.Position.Floored() == here - new Vector2i(1, 0)), Is.True, "The tile it left didn't show.");
                Assert.That(wisps.Any(wisp => wisp.Position.Floored() == here), Is.False, "The tile it stands on showed.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The verb and soap treat things nobody touched like any other, and soap leaves no trace where it found none.</summary>
    [Test]
    public async Task NothingTellsWhoIsPlayed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Setup(pair);
        var delay = 0f;

        await server.WaitAssertion(() =>
        {
            var tracking = server.System<WGScentTrackingSystem>();
            var hands = server.System<SharedHandsSystem>();
            var stranger = entMan.SpawnAttachedTo("MobHuman", scene.Origin.Offset(new Vector2(0f, 6f)));
            Assert.Multiple(() =>
            {
                Assert.That(tracking.HoldsScent(stranger), Is.True);
                Assert.That(tracking.HoldsScent(scene.Item), Is.True);
                Assert.That(tracking.ScentOf(scene.Tracker, stranger), Is.Null);
                Assert.That(tracking.ScentOf(scene.Tracker, scene.Item), Is.Null);
            });

            // A scent and no prints on it, and nobody left to jostle the one with the soap.
            Assert.That(hands.TryPickupAnyHand(scene.Quarry, scene.Item), Is.True);
            Assert.That(hands.TryDrop(scene.Quarry, scene.Item, checkActionBlocker: false), Is.True);
            Walk(entMan, scene.Quarry, 10, 3);
            entMan.RemoveComponent<ForensicsComponent>(scene.Item);
            Assert.That(tracking.ScentOf(scene.Tracker, scene.Item), Is.Not.Null);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var soap = entMan.SpawnAttachedTo("Soap", scene.Origin);
            var cleaner = entMan.GetComponent<CleansForensicsComponent>(soap);
            entMan.EnsureComponent<ForensicsComponent>(soap);
            delay = cleaner.CleanDelay;
            Assert.That(server.System<ForensicsSystem>().TryStartCleaning((soap, cleaner), scene.Tracker, scene.Item), Is.True);
        });
        await pair.RunSeconds(delay + 1f);

        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(server.System<WGScentTrackingSystem>().ScentOf(scene.Tracker, scene.Item), Is.Null, "Soap left the scent.");
            Assert.That(entMan.HasComponent<ForensicsComponent>(scene.Item), Is.False, "Soap left evidence on a clean item.");
        }));

        await pair.CleanReturnAsync();
    }

    public enum Cover
    {
        Suit,
        Ghostly,
        Stealth,
        ModsuitCloak,
        ActiveInvisible,
    }

    /// <summary>A sealed suit or a cloak leaves no trail and no scent on things, and neither does a body players can't see.</summary>
    [Test]
    public async Task CoveredLeavesNothing([Values] Cover cover)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Setup(pair);

        await server.WaitAssertion(() =>
        {
            if (cover == Cover.Suit)
            {
                var inventory = server.System<InventorySystem>();
                foreach (var (slot, proto) in new[] { ("outerClothing", "ClothingOuterHardsuitEVA"), ("head", "ClothingHeadHelmetEVA") })
                {
                    var worn = entMan.SpawnAttachedTo(proto, scene.Origin);
                    Assert.That(inventory.TryEquip(scene.Quarry, worn, slot, silent: true, force: true), Is.True);
                }
            }
            else if (cover == Cover.Stealth)
            {
                entMan.EnsureComponent<StealthComponent>(scene.Quarry);
            }
            else if (cover == Cover.ModsuitCloak)
            {
                entMan.EnsureComponent<ModCloakedComponent>(scene.Quarry);
            }
            else if (cover == Cover.ActiveInvisible)
            {
                entMan.EnsureComponent<EntityActiveInvisibleComponent>(scene.Quarry);
            }
            else
            {
                server.System<VisibilitySystem>().SetLayer(scene.Quarry, (ushort) VisibilityFlags.Ghost);
            }

            var trails = server.System<WGScentTrailSystem>();
            var count = trails.TrailCount;
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(scene.Quarry, scene.Item, checkActionBlocker: false), Is.True);
            Walk(entMan, scene.Quarry, 10, 1);
            Assert.Multiple(() =>
            {
                Assert.That(trails.TrailCount, Is.EqualTo(count));
                Assert.That(trails.BodyScent(scene.Quarry), Is.Null);
                Assert.That(trails.ItemScent(scene.Item, scene.Tracker), Is.Null);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>However far a body walks, its trail holds no more than its limit.</summary>
    [Test]
    public async Task TrailStaysWithinItsLimit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var scene = await Setup(pair);

        await server.WaitAssertion(() =>
        {
            for (var y = 0; y < Width; y++)
                Walk(server.EntMan, scene.Quarry, Length, y);

            var trails = server.System<WGScentTrailSystem>();
            Assert.That(trails.CountMarks(trails.BodyScent(scene.Quarry)!.Value),
                Is.InRange(WGScentTrailSystem.MaxMarks / 2, WGScentTrailSystem.MaxMarks));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A played tracker, a body it can follow and an item, on a floor with gravity.</summary>
    private static async Task<Scene> Setup(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = new Scene();

        await server.WaitPost(() =>
        {
            var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
            for (var x = 0; x < Length; x++)
            for (var y = 0; y < Width; y++)
            {
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            }

            server.System<SharedMapSystem>().SetTiles(map.Grid, tiles);
            entMan.EnsureComponent<GravityComponent>(map.Grid).Enabled = true;

            scene.Origin = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            scene.Tracker = entMan.SpawnAttachedTo(TestTracker, scene.Origin);
            scene.Quarry = entMan.SpawnAttachedTo("MobHuman", scene.Origin);
            scene.Item = entMan.SpawnAttachedTo(Item, scene.Origin);
            entMan.EnsureComponent<WGScentSourceComponent>(scene.Quarry);

            // The test map is a vacuum, and Godmode alone doesn't keep a brain fed in one.
            foreach (var body in new[] { scene.Tracker, scene.Quarry })
            {
                server.System<GodmodeSystem>().EnableGodmode(body);
                entMan.RemoveComponent<BarotraumaComponent>(body);
                entMan.RemoveComponent<RespiratorComponent>(body);
            }

            server.PlayerMan.SetAttachedEntity(pair.Player!, scene.Tracker);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => server.System<WGScentTrailSystem>().RefreshTrackedMaps());
        return scene;
    }

    private static void Walk(IEntityManager entMan, EntityUid mob, int tiles, int row)
    {
        var transform = entMan.System<SharedTransformSystem>();
        for (var x = 0; x < tiles; x++)
        {
            transform.SetLocalPosition(mob, new Vector2(x + 0.5f, row + 0.5f));
        }
    }

    private sealed class Scene
    {
        public EntityCoordinates Origin;
        public EntityUid Tracker;
        public EntityUid Quarry;
        public EntityUid Item;
    }
}
