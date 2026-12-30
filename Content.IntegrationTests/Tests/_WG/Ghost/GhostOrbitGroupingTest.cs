#nullable enable
using System.Linq;
using Content.Server._WG.Ghost;
using Content.Server.Nuke;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Nuke;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>
/// The ghost menu's targets carry the faction and place its two views group by, and only what is happening is listed as an
/// event: an armed nuke is, its disk never is.
/// </summary>
[TestFixture]
[TestOf(typeof(GhostOrbitSystem))]
public sealed class GhostOrbitGroupingTest
{
    [Test]
    public async Task TargetsCarryFactionAndPlace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var orbit = entities.System<GhostOrbitSystem>();

        await server.WaitAssertion(() =>
        {
            var federal = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.EnsureComponent<CompanyComponent>(federal).CompanyName = "TSFCivilian";
            var nobody = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            var targets = orbit.BuildTargets(EntityUid.Invalid, isAdmin: true);
            var fed = targets.Single(t => t.Entity == entities.GetNetEntity(federal));
            var none = targets.Single(t => t.Entity == entities.GetNetEntity(nobody));

            Assert.That(fed.Faction, Is.EqualTo(Loc.GetString("wg-ghost-orbit-faction-tsf")),
                "The Federation's civilian arm is listed under the Federation.");
            Assert.That(fed.FactionColor, Is.Not.Null);
            Assert.That(none.Faction, Is.Null, "A mob with no company has no faction.");
            Assert.That(fed.Place, Is.Not.Null.And.Not.Empty, "Every target says where it is.");
            Assert.That(fed.Place, Is.EqualTo(none.Place), "Two mobs on one map share a place.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyWhatIsHappeningIsAnEvent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var orbit = entities.System<GhostOrbitSystem>();

        await server.WaitAssertion(() =>
        {
            bool Listed(EntityUid uid) => orbit.BuildTargets(EntityUid.Invalid, isAdmin: true)
                .Any(t => t.Entity == entities.GetNetEntity(uid) && t.Category == GhostOrbitCategory.Interest);

            var nuke = entities.SpawnAttachedTo("NuclearBomb", map.GridCoords);
            Assert.That(Listed(nuke), Is.False, "A nuke sitting idle is no event.");
            Assert.That(orbit.BuildTarget(nuke, isAdmin: false)?.Category, Is.EqualTo(GhostOrbitCategory.Object), "It is a thing, and no spot in its station.");
            var nukes = entities.System<NukeSystem>();
            nukes.ArmBomb(nuke);
            Assert.That(entities.GetComponent<NukeComponent>(nuke).Status, Is.EqualTo(NukeStatus.ARMED));
            Assert.That(Listed(nuke), Is.True, "An armed nuke is.");
            nukes.DisarmBomb(nuke);

            // The disk is only a thing, wherever it is, but a ghost can still find it.
            var disk = entities.SpawnAttachedTo("NukeDisk", map.GridCoords);
            CheckDisk("lying loose");
            var carrier = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(carrier, disk), Is.True);
            CheckDisk("in somebody's hand");

            void CheckDisk(string where)
            {
                var rows = orbit.BuildTargets(EntityUid.Invalid, isAdmin: false).Where(t => t.Entity == entities.GetNetEntity(disk)).ToList();
                Assert.That(rows.Select(row => row.Category), Is.EqualTo(new[] { GhostOrbitCategory.Object }), $"The disk {where} is one object and no event.");
                Assert.That(rows[0].Section?.Id, Is.EqualTo("WGGhostPlacesObjects"));
            }
        });

        await pair.CleanReturnAsync();
    }
}
