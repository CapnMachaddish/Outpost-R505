#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>
/// Bounties, pickets and wrecks never spawn beside a reality anchor: with the Lattice's six anchors on a 3 km hexagon
/// round the board's station, every site lands at least <see cref="WGContractSystem.AnchorClearance"/> from each,
/// pushed out past the ring rather than dropped between them.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractAnchorClearanceTest
{
    [Test]
    public async Task SitesKeepClearOfAnchors()
    {
        // Dirty: the test builds a station and anchors the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var pickSite = typeof(WGContractSystem).GetMethod("PickSite", BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(EntityUid), typeof(float), typeof(float), typeof(float), typeof(bool) }, null)!;

        await server.WaitAssertion(() =>
        {
            var station = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            var anchors = new Vector2[6];
            for (var i = 0; i < anchors.Length; i++)
            {
                anchors[i] = new Angle(System.Math.PI / 3 * i).ToVec() * 3000f;
                entMan.SpawnEntity("WGLatticeAnchorMarker", new MapCoordinates(anchors[i], map.MapId));
            }

            for (var i = 0; i < 50; i++)
            {
                var site = (MapCoordinates?) pickSite.Invoke(contracts, new object?[] { station, 2500f, 3500f, 0f, false });
                Assert.That(site, Is.Not.Null, "No site was found outside the anchor ring.");
                foreach (var anchor in anchors)
                {
                    Assert.That(Vector2.Distance(site!.Value.Position, anchor), Is.GreaterThanOrEqualTo(WGContractSystem.AnchorClearance),
                        $"A site at {site.Value.Position} is beside the anchor at {anchor}.");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A bounty or picket also keeps outside the Lattice's ring of primary anchors by its own clearance, so targets no
    /// longer gather just past the anchors round Central.
    /// </summary>
    [Test]
    public async Task HostileSitesKeepOutsideTheLatticeRing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var pickSite = typeof(WGContractSystem).GetMethod("PickSite", BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(EntityUid), typeof(float), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(bool), typeof(WGContract) },
            null)!;
        const float clearance = 3500f;

        await server.WaitAssertion(() =>
        {
            var station = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            var field = entMan.EnsureComponent<Content.Shared._WG.Lattice.WGLatticeFieldComponent>(map.MapUid);
            var ring = server.ProtoMan.Index(field.Profile).AnchorRadius;
            var lattice = entMan.System<Content.Server._WG.Lattice.WGLatticeSystem>();
            Assert.That(lattice.NearRing(map.MapId, new Vector2(ring + clearance - 10f, 0f), clearance), Is.True);
            Assert.That(lattice.NearRing(map.MapId, new Vector2(ring + clearance + 10f, 0f), clearance), Is.False);

            // A band that starts well inside the ring: every site is still pushed out past it.
            for (var i = 0; i < 50; i++)
            {
                var site = (MapCoordinates?) pickSite.Invoke(contracts, new object?[] { station, 4000f, 9000f, 2500f, clearance, true, false, null });
                Assert.That(site, Is.Not.Null, "No site was found outside the Lattice's ring.");
                Assert.That(site!.Value.Position.Length(), Is.GreaterThanOrEqualTo(ring + clearance),
                    $"A site at {site.Value.Position} is inside the Lattice's clearance.");
            }

            // With no clearance asked, the same band uses the space inside it.
            var near = false;
            for (var i = 0; i < 50 && !near; i++)
            {
                var site = (MapCoordinates?) pickSite.Invoke(contracts, new object?[] { station, 4000f, 9000f, 2500f, 0f, true, false, null });
                near = site is { } found && found.Position.Length() < ring + clearance;
            }

            Assert.That(near, Is.True, "Work that asks no Lattice clearance may still be placed nearer.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A spaced site keeps <see cref="WGContractSystem.SiteSpacing"/> from another live contract's site while its band has
    /// room, and gives that up rather than leave its band when it has none.
    /// </summary>
    [Test]
    public async Task SitesKeepApartFromOtherWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var pickSite = typeof(WGContractSystem).GetMethod("PickSite", BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(EntityUid), typeof(float), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(bool), typeof(WGContract) },
            null)!;
        var all = (Dictionary<int, WGContract>) typeof(WGContractSystem)
            .GetField("_contracts", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(contracts)!;

        await server.WaitAssertion(() =>
        {
            var station = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            var otherAt = new Vector2(6000f, 0f);
            var other = new WGContract { Id = -1, Status = WGContractStatus.Active, Site = new MapCoordinates(otherAt, map.MapId) };
            all[other.Id] = other;
            try
            {
                for (var i = 0; i < 50; i++)
                {
                    var site = (MapCoordinates?) pickSite.Invoke(contracts, new object?[] { station, 5000f, 7000f, 0f, 0f, true, false, null });
                    Assert.That(site, Is.Not.Null, "No site was found in a band with room.");
                    Assert.That(Vector2.Distance(site!.Value.Position, otherAt), Is.GreaterThanOrEqualTo(WGContractSystem.SiteSpacing),
                        $"A site at {site.Value.Position} is beside another contract's site.");
                }

                // Every point of this band is near the other site: the spacing is dropped before the band is widened.
                other.Site = new MapCoordinates(Vector2.Zero, map.MapId);
                for (var i = 0; i < 20; i++)
                {
                    var site = (MapCoordinates?) pickSite.Invoke(contracts, new object?[] { station, 2500f, 2900f, 0f, 0f, true, false, null });
                    Assert.That(site, Is.Not.Null, "A busy band got no site at all.");
                    Assert.That(site!.Value.Position.Length(), Is.LessThanOrEqualTo(2901f), "A busy band was widened for room apart.");
                }
            }
            finally
            {
                all.Remove(other.Id);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Ambushes and picket raiders don't come in beside a player who isn't the contract's crew. The crew, and anyone
    /// aboard a grid one of them stands on, don't count.
    /// </summary>
    [Test]
    public async Task RaidersComeInClearOfBystanders()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var bystanderNear = typeof(WGContractSystem).GetMethod("BystanderNear", BindingFlags.Instance | BindingFlags.NonPublic)!;

        await server.WaitAssertion(() =>
        {
            var spot = new Vector2(20000f, 0f);
            var player = entMan.SpawnEntity("MobHuman", new MapCoordinates(spot, map.MapId));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Bystander").Owner, player);

            bool Near(MapCoordinates at, params EntityUid[] crew) => (bool) bystanderNear.Invoke(contracts, new object[] { at, crew.ToList() })!;
            var near = new MapCoordinates(spot + new Vector2(WGContractSystem.BystanderClearance - 100f, 0f), map.MapId);
            var far = new MapCoordinates(spot + new Vector2(WGContractSystem.BystanderClearance + 100f, 0f), map.MapId);
            Assert.That(Near(near), Is.True, "Raiders could come in beside a player who isn't the crew.");
            Assert.That(Near(far), Is.False, "A player past the clearance kept raiders away.");
            Assert.That(Near(near, player), Is.False, "The crew kept their own raiders away.");

            // Aboard a grid one of the crew stands on, a player rides with them.
            var crewMate = entMan.SpawnEntity("MobHuman", map.GridCoords);
            xforms.SetCoordinates(player, map.GridCoords);
            var aboard = xforms.GetMapCoordinates(map.Grid.Owner);
            Assert.That(Near(aboard), Is.True, "A player aboard a ship with no crew on it was not a bystander.");
            Assert.That(Near(aboard, crewMate), Is.False, "A passenger aboard the crew's ship kept their raiders away.");
        });

        await pair.CleanReturnAsync();
    }
}
