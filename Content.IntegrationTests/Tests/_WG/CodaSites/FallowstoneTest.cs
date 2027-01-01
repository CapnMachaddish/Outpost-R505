#nullable enable
using System.Linq;
using Content.Server._WG.CodaSites;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.CodaSites;
using Content.Shared.Tag;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.CodaSites;

/// <summary>
/// Every piece of Fallowstone, drawn for it or a home taken from one of the worlds, has a dock, the colony's
/// transponder, the survey array's plans and its records, and nobody in it; and the site is placed as one of them.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCodaSiteSystem))]
public sealed class FallowstoneTest
{
    [Test]
    public async Task EveryPieceHoldsWhatIsLookedFor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var protos = server.ResolveDependency<IPrototypeManager>();
            var loader = server.System<MapLoaderSystem>();
            var tags = server.System<TagSystem>();
            var sites = server.System<WGCodaSiteSystem>();
            var site = protos.Index<WGCodaSitePrototype>("WGCodaSiteFallowstone");
            var pieces = site.Variants.Prepend(site.Map).ToList();
            Assert.That(pieces, Has.Count.GreaterThanOrEqualTo(3), "Fallowstone is the same piece every round.");

            var offset = 0f;
            foreach (var path in pieces)
            {
                offset += 200f;
                Assert.That(loader.TryLoadGrid(map.MapId, path, out var loaded, offset: new System.Numerics.Vector2(offset, 0f)), Is.True,
                    $"{path} didn't load.");
                var grid = loaded!.Value.Owner;
                // A home from one of the worlds is made a piece of the colony; a piece drawn for it is left as it is.
                sites.PrepareFallowstone(grid);
                Assert.That(entMan.EntityQuery<Content.Shared.Mobs.Components.MobStateComponent, TransformComponent>()
                    .Count(e => e.Item2.GridUid == grid && !entMan.IsQueuedForDeletion(e.Item2.Owner)), Is.Zero, $"{path} still has somebody in it.");

                int Count<T>() where T : IComponent
                {
                    return entMan.EntityQuery<T, TransformComponent>().Count(e => e.Item2.GridUid == grid);
                }

                Assert.That(Count<DockingComponent>(), Is.GreaterThanOrEqualTo(1), $"{path} has no dock.");
                var sets = entMan.AllEntityQueryEnumerator<WGFallowstoneBeaconComponent, TransformComponent, MetaDataComponent>();
                var where = new System.Collections.Generic.List<string>();
                while (sets.MoveNext(out var set, out _, out var at, out var meta))
                    where.Add($"{set} grid {at.GridUid} parent {at.ParentUid} at {at.LocalPosition} paused {meta.EntityPaused} life {meta.EntityLifeStage}");
                Assert.That(Count<WGFallowstoneBeaconComponent>(), Is.EqualTo(1),
                    $"{path} has no transponder. This grid is {grid}; transponders: {string.Join("; ", where)}");
                var plans = entMan.EntityQuery<MetaDataComponent, TransformComponent>()
                    .Count(e => e.Item2.GridUid == grid && e.Item1.EntityPrototype?.ID == "WGAsfBlueprintSurveyArray");
                Assert.That(plans, Is.EqualTo(1), $"{path} doesn't hold the survey array's plans.");
                var records = entMan.EntityQuery<TagComponent, TransformComponent>()
                    .Count(e => e.Item2.GridUid == grid && tags.HasTag(e.Item1, "WGFallowstoneRecord"));
                Assert.That(records, Is.GreaterThanOrEqualTo(3), $"{path} has too few records.");
            }

            entMan.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
            Assert.That(sites.TryPlace(map.MapUid, site, out var placed), Is.True, "Fallowstone wasn't placed.");
            Assert.That(entMan.GetComponent<WGCodaSiteGridComponent>(placed).Site, Is.EqualTo(site.ID));
        });

        await pair.CleanReturnAsync();
    }
}
