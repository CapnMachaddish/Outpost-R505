#nullable enable
using System.Linq;
using Content.Server._WG.Ghost;
using Content.Server.Warps;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Companies;
using Content.Shared._WG.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>What the ghost menu's list says of ships, owners, accounts and NPCs, and to whom.</summary>
[TestFixture]
[TestOf(typeof(GhostOrbitSystem))]
public sealed class GhostOrbitListTest
{
    /// <summary>A hull with a deed is one ship however many warp points it has; a hull without one is a place.</summary>
    [Test]
    public async Task AShipIsOneEntryAndSoIsAStation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var map = await pair.CreateTestMap();
        var elsewhere = await pair.CreateTestMap();
        var crew = await server.AddDummySession("ghost-list-crew");

        await server.WaitAssertion(() =>
        {
            var ship = map.Grid.Owner;
            var station = elsewhere.Grid.Owner;
            entities.EnsureComponent<ShuttleDeedComponent>(ship);
            entities.System<MetaDataSystem>().SetEntityName(ship, "Marrow Lark");
            entities.System<MetaDataSystem>().SetEntityName(station, "Quiet Outpost");
            foreach (var coordinates in new[] { map.GridCoords, map.GridCoords, elsewhere.GridCoords })
                entities.EnsureComponent<WarpPointComponent>(entities.SpawnAttachedTo("WarpPoint", coordinates));

            var body = Play(entities, crew, entities.SpawnAttachedTo("MobHuman", map.GridCoords));

            var targets = orbit.BuildTargets(EntityUid.Invalid, isAdmin: false);
            var ships = targets.Where(t => t.Category == GhostOrbitCategory.Ship).ToList();
            Assert.That(ships.Count(t => t.Entity == entities.GetNetEntity(ship)), Is.EqualTo(1), "Two warp points on one hull are one ship.");
            Assert.That(ships.Any(t => t.Entity == entities.GetNetEntity(station)), Is.False, "A station is not a ship.");
            Assert.That(targets.Count(t => t.Category == GhostOrbitCategory.Location && t.Hull == entities.GetNetEntity(ship)), Is.Zero,
                "A ship's warp points aren't listed on their own.");
            Assert.That(targets.Single(t => t.Entity == entities.GetNetEntity(body)).Hull, Is.EqualTo(entities.GetNetEntity(ship)),
                "Somebody aboard is listed with the ship.");
            Assert.That(targets.Any(t => t.Category == GhostOrbitCategory.Location && t.Hull == entities.GetNetEntity(station)), Is.True,
                "A station's warp point is listed with its place.");
            Assert.That(targets.Count(t => t.Category == GhostOrbitCategory.Place && t.Entity == entities.GetNetEntity(station)), Is.EqualTo(1),
                "The station itself is one place, with nobody there.");
            Assert.That(targets.Any(t => t.Category == GhostOrbitCategory.Place && t.Entity == entities.GetNetEntity(ship)), Is.False, "A ship is no place.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Everybody's list has the dead and the disconnected. An admin finds them by account; nobody else's list has a trace of one.</summary>
    [Test]
    public async Task OnlyAdminsGetAccounts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var map = await pair.CreateTestMap();
        var fallen = await server.AddDummySession("ghost-list-fallen");
        var away = await server.AddDummySession("ghost-list-away");

        // A session joins the game a little after it connects, which would put one that left again back into its body.
        for (var i = 0; i < 100 && (fallen.Status != SessionStatus.InGame || away.Status != SessionStatus.InGame); i++)
            await pair.RunTicksSync(1);
        Assert.That(away.Status, Is.EqualTo(SessionStatus.InGame), "The player never joined the game.");

        EntityUid corpse = default, sleeper = default;
        await server.WaitPost(() =>
        {
            entities.EnsureComponent<ShipOwnershipComponent>(map.Grid.Owner).OwnerUserId = away.UserId;
            corpse = Play(entities, fallen, entities.SpawnAttachedTo("MobHuman", map.GridCoords));
            sleeper = Play(entities, away, entities.SpawnAttachedTo("MobHuman", map.GridCoords));
        });
        await server.RemoveDummySession(away);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            server.System<MobStateSystem>().ChangeMobState(corpse, MobState.Dead);

            var admin = orbit.BuildTargets(EntityUid.Invalid, isAdmin: true);
            var dead = admin.Single(t => t.Username == fallen.Name && t.Category != GhostOrbitCategory.Ship);
            Assert.That(dead.Entity, Is.EqualTo(entities.GetNetEntity(corpse)));
            Assert.That(dead.Category, Is.EqualTo(GhostOrbitCategory.Dead));
            var gone = admin.Single(t => t.Username == away.Name && t.Category != GhostOrbitCategory.Ship);
            Assert.That(gone.Entity, Is.EqualTo(entities.GetNetEntity(sleeper)));
            Assert.That(gone.Disconnected, Is.True);

            var ordinary = orbit.BuildTargets(EntityUid.Invalid, isAdmin: false);
            Assert.That(ordinary.Single(t => t.Entity == entities.GetNetEntity(corpse)).Category, Is.EqualTo(GhostOrbitCategory.Dead));
            Assert.That(ordinary.Single(t => t.Entity == entities.GetNetEntity(sleeper)).Category, Is.EqualTo(GhostOrbitCategory.Disconnected));
            foreach (var target in ordinary)
            {
                Assert.That(target.Username, Is.Null, $"{target.Name} carries a username.");
                Assert.That(target.Playtime, Is.Null, $"{target.Name} carries a playtime.");
                Assert.That(target.Balance, Is.Null, $"{target.Name} carries a bank balance.");
                Assert.That(target.Antagonist, Is.False, $"{target.Name} is marked as an antagonist.");
                Assert.That(target.AdminOnly, Is.False, $"{target.Name} is for admins only.");
            }

            Assert.That(orbit.BuildTarget(corpse, isAdmin: true)!.Value.Username, Is.EqualTo(fallen.Name));
            Assert.That(orbit.BuildTarget(corpse, isAdmin: false)!.Value.Username, Is.Null, "The folded menu's answer keeps it back too.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The player-run company is the one on the ID, which any ghost can read by examining it. Without such an ID there is none,
    /// for an admin either.
    /// </summary>
    [Test]
    public async Task TheCompanyIsTheOneOnTheId()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var map = await pair.CreateTestMap();
        var session = await server.AddDummySession("ghost-list-member");
        for (var i = 0; i < 100 && session.Status != SessionStatus.InGame; i++)
            await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            var member = Play(entities, session, entities.SpawnAttachedTo("MobHuman", map.GridCoords));
            foreach (var isAdmin in new[] { false, true })
            {
                Assert.That(Listed(isAdmin).Company, Is.Null);
                Assert.That(Listed(isAdmin).CompanyTag, Is.Null);
            }

            var card = entities.SpawnAttachedTo("PassengerIDCard", map.GridCoords);
            var marker = entities.EnsureComponent<WGCompanyIdComponent>(card);
            marker.Company = "Marrow Freight";
            marker.Tag = "MRW";
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(member, card), Is.True, "Precondition: the ID is in hand.");
            foreach (var isAdmin in new[] { false, true })
            {
                Assert.That(Listed(isAdmin).Company, Is.EqualTo("Marrow Freight"));
                Assert.That(Listed(isAdmin).CompanyTag, Is.EqualTo("MRW"));
            }

            GhostOrbitTarget Listed(bool isAdmin) => orbit.BuildTargets(EntityUid.Invalid, isAdmin).Single(target => target.Entity == entities.GetNetEntity(member));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An ordinary ghost's owner link needs the name on the deed. The account behind it only counts for admins.</summary>
    [Test]
    public async Task OwnerLinksGoByNameForGhosts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var map = await pair.CreateTestMap();
        var owner = await server.AddDummySession("ghost-list-owner");

        await server.WaitAssertion(() =>
        {
            var ship = map.Grid.Owner;
            var body = Play(entities, owner, entities.SpawnAttachedTo("MobHuman", map.GridCoords));
            var names = entities.System<MetaDataSystem>();
            names.SetEntityName(body, "Second Character");
            entities.EnsureComponent<ShipOwnershipComponent>(ship).OwnerUserId = owner.UserId;
#pragma warning disable RA0002
            entities.EnsureComponent<ShuttleDeedComponent>(ship).ShuttleOwner = "First Character";
#pragma warning restore RA0002

            GhostOrbitTarget Ship(bool admin)
            {
                var listed = orbit.BuildTargets(EntityUid.Invalid, admin).Single(t => t.Entity == entities.GetNetEntity(ship));
                Assert.That(orbit.BuildTarget(ship, admin)!.Value.Owner, Is.EqualTo(listed.Owner), "The folded menu's answer has another owner than the list.");
                return listed;
            }

            Assert.That(Ship(false).OwnerName, Is.EqualTo("First Character"));
            Assert.That(Ship(false).Owner.Valid, Is.False, "The link would show that two characters are one player.");
            Assert.That(Ship(true).Owner, Is.EqualTo(entities.GetNetEntity(body)), "An admin's link goes by the account.");

            names.SetEntityName(body, "First Character");
            Assert.That(Ship(false).Owner, Is.EqualTo(entities.GetNetEntity(body)), "The name on the deed links to whoever has it.");

            names.SetEntityName(Play(entities, null, entities.SpawnAttachedTo("MobHuman", map.GridCoords)), "First Character");
            Assert.That(Ship(false).Owner, Is.EqualTo(entities.GetNetEntity(body)), "An NPC of the same name doesn't count.");

            entities.GetComponent<ShipOwnershipComponent>(ship).OwnerUserId = new NetUserId(System.Guid.NewGuid());
            Assert.That(Ship(true).Owner.Valid, Is.False, "An admin is shown somebody else of the owner's name.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A folded menu hears where its target is now, not where it was when a list was last built.</summary>
    [Test]
    public async Task AWatchedThingIsWhereItIsNow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var map = await pair.CreateTestMap();
        var elsewhere = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var (grid, name) in new[] { (map.Grid.Owner, "Marrow Lark"), (elsewhere.Grid.Owner, "Dust Runner") })
            {
                entities.EnsureComponent<ShuttleDeedComponent>(grid);
                entities.System<MetaDataSystem>().SetEntityName(grid, name);
            }

            var disk = entities.SpawnAttachedTo("NukeDisk", map.GridCoords);
            orbit.SharedTargets(EntityUid.Invalid, isAdmin: false);
            Assert.That(orbit.BuildTarget(disk, isAdmin: false)?.Hull, Is.EqualTo(entities.GetNetEntity(map.Grid.Owner)));

            entities.System<SharedTransformSystem>().SetCoordinates(disk, elsewhere.GridCoords);
            var now = orbit.BuildTarget(disk, isAdmin: false);
            Assert.That(now?.Hull, Is.EqualTo(entities.GetNetEntity(elsewhere.Grid.Owner)), "The answer came from the old list.");
            Assert.That(now?.Category, Is.EqualTo(GhostOrbitCategory.Object));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>NPCs are counted, and listed only for a menu that asks.</summary>
    [Test]
    public async Task NpcsComeOnlyWhenAsked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = entities.GetNetEntity(entities.SpawnAttachedTo("MobHuman", map.GridCoords));
            Assert.That(orbit.BuildTargets(EntityUid.Invalid, isAdmin: false, npcs: false).Any(t => t.Category == GhostOrbitCategory.Npc), Is.False);
            Assert.That(orbit.BuildTargets(EntityUid.Invalid, isAdmin: false, npcs: true).Any(t => t.Entity == mob), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Puts a player into a body with a new mind, or leaves the body mindless.</summary>
    private static EntityUid Play(IEntityManager entities, ICommonSession? session, EntityUid body)
    {
        if (session == null)
            return body;

        var minds = entities.System<SharedMindSystem>();
        minds.TransferTo(minds.CreateMind(session.UserId).Owner, body);
        return body;
    }
}
