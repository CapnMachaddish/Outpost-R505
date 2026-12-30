#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server._WG.Underground;
using Content.Shared.Examine;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>Examining the Filthy Grail's night window up close says when its missing stock comes back (suggestion 2766).</summary>
[TestFixture]
[TestOf(typeof(WGHollowVendorSystem))]
public sealed class HollowVendorExamineTest
{
    [Test]
    public async Task ExamineTellsTheRestock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var window = entMan.SpawnAttachedTo("WGHollowVendor", map.GridCoords);
            var viewer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var contracts = entMan.System<WGContractSystem>();
            var store = entMan.GetComponent<StoreComponent>(window);
            var missing = store.FullListingsCatalog.Count(listing => listing.Categories.Overlaps(store.Categories)
                && listing.OriginalCost.TryGetValue("Telecrystal", out var price) && price >= 25
                && !contracts.InStock(listing.ID));
            Assert.That(missing, Is.GreaterThan(1));

            var passed = server.ResolveDependency<IGameTiming>().CurTime.TotalMinutes % 30;
            var time = TimeSpan.FromMinutes(30 - passed).ToString(@"mm\:ss");
            var line = loc.GetString("wg-hollow-restock", ("count", missing), ("time", time));
            Assert.That(Text(window, viewer), Does.Contain(line));

            var other = entMan.SpawnAttachedTo("VendingMachineSyndieContraband", map.GridCoords);
            Assert.That(Text(other, viewer), Does.Not.Contain(time), "This one always has everything.");

            var transform = entMan.System<SharedTransformSystem>();
            transform.SetMapCoordinates(viewer, transform.GetMapCoordinates(window).Offset(new Vector2(8f, 0f)));
            Assert.That(Text(window, viewer), Does.Not.Contain(time), "Too far to read it.");
        });

        await pair.CleanReturnAsync();

        string Text(EntityUid uid, EntityUid viewer) => entMan.System<ExamineSystemShared>().GetExamineText(uid, viewer).ToString();
    }
}
