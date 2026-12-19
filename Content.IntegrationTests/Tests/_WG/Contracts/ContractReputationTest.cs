#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Contracts;
using Content.Server.Database;
using Content.Shared._WG.Contracts;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Standing is per character: loads on any body, survives restarts, follows renames and deletes, and pays retainers once.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractReputationTest
{
    private const string Contractor = "WGContractorSevastopol";
    private const string Other = "WGContractorMMC";

    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString()[..6]}";

    /// <summary>Waits for a character's stored standing to be read.</summary>
    private static async Task Loaded(TestPair pair, WGContractSystem contracts, WGContractHolder holder)
    {
        for (var i = 0; i < 120 && !contracts.StandingLoaded(holder); i++)
        {
            await pair.RunTicksSync(5);
        }

        Assert.That(contracts.StandingLoaded(holder), Is.True, $"{holder.Character}'s standing never loaded.");
    }

    /// <summary>Waits for a stored row to hold the expected points.</summary>
    internal static async Task<int?> Stored(TestPair pair, IServerDbManager db, WGContractHolder holder, string contractor, int expected)
    {
        int? points = null;
        for (var i = 0; i < 60; i++)
        {
            var rows = await db.GetContractStandingAsync(holder.User.UserId, holder.Character);
            points = rows.FirstOrDefault(r => r.Contractor == contractor)?.Points;
            if (points == expected)
                break;

            await pair.RunTicksSync(5);
        }

        return points;
    }

    /// <summary>A player put in a body on a grid that is no station, as a crew ship's crew are, has their standing loaded for that character.</summary>
    [Test]
    public async Task JoiningAnywhereLoadsStanding()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var name = Unique("Crew Hand");
        var holder = new WGContractHolder(pair.Player!.UserId, name);
        await db.SetContractStandingAsync(holder.User.UserId, name, Contractor, 1200, -1, 1, 1200);

        await server.WaitPost(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var mind = minds.CreateMind(pair.Player.UserId, name);
            minds.TransferTo(mind.Owner, mob);
        });

        await Loaded(pair, contracts, holder);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(1200), "Joining off station lost the character's standing.");
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1), "Joining off station lost the favours owed.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A new body (a clone), a ghost and coming back all keep the character's standing, and changes on the way are stored.</summary>
    [Test]
    public async Task NewBodiesAndGhostsKeepStanding()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var name = Unique("Cloned Hand");
        var holder = new WGContractHolder(pair.Player!.UserId, name);
        await db.SetContractStandingAsync(holder.User.UserId, name, Contractor, 800, -1, 0, 800);

        EntityUid mind = default, first = default;
        await server.WaitPost(() =>
        {
            first = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            mind = minds.CreateMind(pair.Player.UserId, name).Owner;
            minds.TransferTo(mind, first);
        });

        await Loaded(pair, contracts, holder);
        await server.WaitAssertion(() =>
        {
            var clone = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            minds.TransferTo(mind, clone);
            Assert.That(contracts.HolderOf(clone), Is.EqualTo(holder), "A new body is a different character.");
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(800));
            contracts.GrantStanding(clone, Contractor, 100);

            var ghost = entMan.SpawnAttachedTo("MobObserver", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            minds.TransferTo(mind, ghost);
            Assert.That(contracts.HolderOf(ghost), Is.Null, "A ghost should hold no standing of its own.");
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(900), "Ghosting lost the character's standing.");

            minds.TransferTo(mind, clone);
            Assert.That(contracts.HolderOf(clone), Is.EqualTo(holder));
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(900), "Coming back lost the character's standing.");
        });

        Assert.That(await Stored(pair, db, holder, Contractor, 900), Is.EqualTo(900), "A change made in a new body was not stored.");
        await pair.CleanReturnAsync();
    }

    /// <summary>Each character of a player, and each player with a character of the same name, holds their own standing.</summary>
    [Test]
    public async Task CharactersAndPlayersAreKeptApart()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        var stranger = new NetUserId(Guid.NewGuid());
        var name = Unique("Shared Name");
        var first = new WGContractHolder(user, name);
        var second = new WGContractHolder(user, Unique("Second Character"));
        var namesake = new WGContractHolder(stranger, name);
        await db.SetContractStandingAsync(user.UserId, first.Character, Contractor, 2000, -1, 0, 2000);
        await db.SetContractStandingAsync(user.UserId, second.Character, Contractor, 300, -1, 0, 300);

        await server.WaitPost(() =>
        {
            contracts.EnsureLoaded(first);
            contracts.EnsureLoaded(second);
            contracts.EnsureLoaded(namesake);
        });
        await Loaded(pair, contracts, first);
        await Loaded(pair, contracts, second);
        await Loaded(pair, contracts, namesake);

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.Standing(first, Contractor), Is.EqualTo(2000));
            Assert.That(contracts.Standing(second, Contractor), Is.EqualTo(300), "A player's second character took the first's standing.");
            Assert.That(contracts.Standing(namesake, Contractor), Is.Zero, "Another player's character of the same name took its standing.");
            contracts.GrantStanding(second, Other, 250);
            Assert.That(contracts.Standing(first, Other), Is.Zero, "Standing earned by one character went to another.");
        });

        Assert.That(await Stored(pair, db, second, Other, 250), Is.EqualTo(250));
        var firstRows = await db.GetContractStandingAsync(user.UserId, first.Character);
        Assert.That(firstRows.Any(r => r.Contractor == Other), Is.False, "A stored change landed on the wrong character.");
        await pair.CleanReturnAsync();
    }

    /// <summary>Standing changed before the stored row is read is added to it, not lost or written over it.</summary>
    [Test]
    public async Task ChangesBeforeLoadingMerge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var holder = new WGContractHolder(new NetUserId(Guid.NewGuid()), Unique("Early Bird"));
        await db.SetContractStandingAsync(holder.User.UserId, holder.Character, Contractor, 500, -1, 0, 500);

        await server.WaitPost(() => contracts.GrantStanding(holder, Contractor, 100));
        await Loaded(pair, contracts, holder);
        await server.WaitAssertion(() =>
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(600), "A change before loading was lost or replaced the stored standing."));
        Assert.That(await Stored(pair, db, holder, Contractor, 600), Is.EqualTo(600));
        await pair.CleanReturnAsync();
    }

    /// <summary>Standing, favours and stories outlast the round: cleared from memory at the restart, read back as they were.</summary>
    [Test]
    public async Task StandingOutlastsTheRound()
    {
        // Dirty: the test raises a round restart cleanup.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var holder = new WGContractHolder(new NetUserId(Guid.NewGuid()), Unique("Old Hand"));
        var story = server.ProtoMan.EnumeratePrototypes<WGContractStoryPrototype>().First(s => !s.Sector && s.Chapters.Count > 1);

        await server.WaitPost(() => contracts.EnsureLoaded(holder));
        await Loaded(pair, contracts, holder);
        await server.WaitPost(() =>
        {
            contracts.GrantStanding(holder, Contractor, 1750);
            Assert.That(contracts.AdminSetFavours(holder, Contractor, 2, "test"), Is.Null);
            contracts.SetStoryChapters(holder, story.ID, 1);
        });

        Assert.That(await Stored(pair, db, holder, Contractor, 1750), Is.EqualTo(1750));
        for (var i = 0; i < 60 && (await db.GetContractStoriesAsync(holder.User.UserId, holder.Character)).All(s => s.Chapters != 1); i++)
        {
            await pair.RunTicksSync(5);
        }

        await server.WaitPost(() => server.EntMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent()));
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.StandingLoaded(holder), Is.False);
            Assert.That(contracts.Standing(holder, Contractor), Is.Zero);
            contracts.EnsureLoaded(holder);
        });

        await Loaded(pair, contracts, holder);
        for (var i = 0; i < 60 && !contracts.StoriesLoaded(holder); i++)
        {
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(1750), "Standing was lost between rounds.");
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(2), "Favours were lost between rounds.");
            Assert.That(contracts.StoryChapters(holder, story.ID), Is.EqualTo(1), "Story progress was lost between rounds.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Retainers are paid once a round, and only to a character in the round: never to one an admin looks up.</summary>
    [Test]
    public async Task RetainersPayOnceAndOnlyInTheRound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var table = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding");
        var senior = table.Ranks.Last(r => r.Retainer > 0);
        var lesser = table.Ranks.First(r => r.Retainer > 0 && r.Retainer < senior.Retainer);
        var holder = new WGContractHolder(pair.Player!.UserId, Unique("Away Senior"));
        await db.SetContractStandingAsync(holder.User.UserId, holder.Character, Contractor, senior.From, -1, 0, senior.From);
        await db.SetContractStandingAsync(holder.User.UserId, holder.Character, Other, lesser.From, -1, 0, lesser.From);
        Assert.That(table.RetainerContractors, Is.EqualTo(1), "The test expects one contractor's retainer a shift.");

        await server.WaitPost(() => contracts.EnsureLoaded(holder));
        await Loaded(pair, contracts, holder);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.Owed(holder), Is.Zero, "A character not in the round was paid a retainer.");
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var mind = minds.CreateMind(holder.User, holder.Character);
            minds.TransferTo(mind.Owner, mob);
            contracts.EnsureLoaded(holder);
            Assert.That(contracts.Owed(holder), Is.EqualTo(senior.Retainer),
                "A character in the round was not paid their largest retainer alone.");
            contracts.EnsureLoaded(holder);
            Assert.That(contracts.Owed(holder), Is.EqualTo(senior.Retainer), "A retainer was paid twice in a round.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What admins set is held and stored: standing set and moved, favours, a story; setting waits for the stored row.</summary>
    [Test]
    public async Task AdminChangesHold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var holder = new WGContractHolder(new NetUserId(Guid.NewGuid()), Unique("Admin Subject"));
        var story = server.ProtoMan.EnumeratePrototypes<WGContractStoryPrototype>().First(s => !s.Sector);
        await db.SetContractStandingAsync(holder.User.UserId, holder.Character, Contractor, 400, -1, 0, 400);

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.AdminSetStanding(holder, Contractor, 3000, "test"), Is.Not.Null, "Setting standing before it loads should wait.");
            Assert.That(contracts.AdminSetStanding(holder, "WGNoSuchContractor", 1, "test"), Is.Not.Null);
        });

        await Loaded(pair, contracts, holder);
        for (var i = 0; i < 60 && !contracts.StoriesLoaded(holder); i++)
        {
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(400));
            Assert.That(contracts.AdminSetStanding(holder, Contractor, 3000, "test"), Is.Null);
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(3000));
            Assert.That(contracts.AdminAddStanding(holder, Contractor, -500, "test"), Is.Null);
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(2500));
            Assert.That(contracts.AdminSetFavours(holder, Contractor, 99, "test"), Is.Null);
            var table = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding");
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(table.MaxFavours), "Favours went past the most held.");
            Assert.That(contracts.AdminSetStory(holder, story.ID, story.Chapters.Count, "test"), Is.Null);
            Assert.That(contracts.StoryFinished(holder, story.ID), Is.True);
        });

        Assert.That(await Stored(pair, db, holder, Contractor, 2500), Is.EqualTo(2500), "An admin's change was not stored.");

        // Looked up while away, the character is listed in the admin window with their standing, after those in the round.
        await server.WaitAssertion(() =>
        {
            var state = server.System<WGContractAdminSystem>().BuildState(false, new System.Collections.Generic.List<WGContractHolder> { holder });
            var listed = state.Characters.SingleOrDefault(c => c.Character == holder.Character);
            Assert.That(listed, Is.Not.Null, "A looked-up character was not listed.");
            Assert.That(listed!.Online, Is.False);
            Assert.That(listed.Standing.Single(s => s.Contractor == Contractor).Points, Is.EqualTo(2500));
        });
        await pair.CleanReturnAsync();
    }

    private static HumanoidCharacterProfile Profile(string name) => HumanoidCharacterProfile.DefaultWithSpecies().WithName(name);

    /// <summary>An admin look-up of an away character doesn't drift their standing.</summary>
    [Test]
    public async Task LookUpsLeaveTheRecord()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var name = Unique("Away Hand");
        var holder = new WGContractHolder(pair.Player!.UserId, name);
        var drift = server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>().Index<WGContractorPrototype>(Contractor).Drift;
        Assert.That(drift, Is.GreaterThan(0), "The test contractor no longer lets bad standing recover.");
        await db.SetContractStandingAsync(holder.User.UserId, name, Contractor, -400, -1, 0, 0);

        await server.WaitPost(() => contracts.EnsureLoaded(holder));
        await Loaded(pair, contracts, holder);
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(-400), "Looking a character up mended their standing."));
        Assert.That((await db.GetContractStandingAsync(holder.User.UserId, name)).Single().Points, Is.EqualTo(-400),
            "Looking a character up changed their stored record.");

        await server.WaitPost(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            minds.TransferTo(minds.CreateMind(pair.Player.UserId, name).Owner, mob);
        });
        var mended = WGContractSystem.Drifted(-400, drift);
        Assert.That(await Stored(pair, db, holder, Contractor, mended), Is.EqualTo(mended), "Coming into the round did not mend what a look-up left.");
        await server.WaitAssertion(() => Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(mended)));
        await pair.CleanReturnAsync();
    }

    /// <summary>A rename moves the record; a rename onto another slot's name sets the renamed record aside.</summary>
    [Test]
    public async Task RenamesCarryTheRecord()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var user = pair.Player!.UserId;
        var oldName = Unique("Before Rename");
        var newName = Unique("After Rename");
        var old = new WGContractHolder(user, oldName);
        var renamed = new WGContractHolder(user, newName);
        await db.SetContractStandingAsync(user.UserId, oldName, Contractor, 900, -1, 1, 900);

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            minds.TransferTo(minds.CreateMind(user, oldName).Owner, mob);
        });
        await Loaded(pair, contracts, old);

        await server.WaitAssertion(() =>
        {
            var slots = new System.Collections.Generic.Dictionary<int, ICharacterProfile> { [0] = Profile(oldName) };
            contracts.ProfileSaved(user, 0, slots, Profile(newName));
            Assert.That(contracts.HolderOf(mob), Is.EqualTo(renamed), "The body in the round did not follow the rename.");
            Assert.That(contracts.MobOf(renamed), Is.EqualTo(mob));
            Assert.That(contracts.Standing(renamed, Contractor), Is.EqualTo(900), "The standing held this round did not follow the rename.");
            Assert.That(contracts.Favours(renamed, Contractor), Is.EqualTo(1));
            Assert.That(contracts.Standing(old, Contractor), Is.Zero);
            contracts.GrantStanding(mob, Contractor, 100);
        });

        Assert.That(await Stored(pair, db, renamed, Contractor, 1000), Is.EqualTo(1000), "The record was not stored under the new name.");
        Assert.That(await db.GetContractStandingAsync(user.UserId, oldName), Is.Empty, "The old name kept a record.");

        // A second slot already named as the rename asks: its record stays its own, and the renamed one is set aside.
        var other = Unique("Taken Name");
        var third = Unique("Third Name");
        await db.SetContractStandingAsync(user.UserId, third, Contractor, 300, -1, 0, 300);
        await db.SetContractStandingAsync(user.UserId, other, Contractor, 500, -1, 0, 500);
        await server.WaitPost(() =>
        {
            var slots = new System.Collections.Generic.Dictionary<int, ICharacterProfile> { [0] = Profile(third), [1] = Profile(other) };
            contracts.ProfileSaved(user, 0, slots, Profile(other));
        });
        for (var i = 0; i < 60 && (await db.GetContractStandingAsync(user.UserId, third)).Count > 0; i++)
        {
            await pair.RunTicksSync(5);
        }

        Assert.That(await db.GetContractStandingAsync(user.UserId, third), Is.Empty,
            "A new character given the old name would inherit the renamed one's record.");
        Assert.That((await db.GetContractStandingAsync(user.UserId, other)).Single().Points, Is.EqualTo(500),
            "A rename onto another slot's name took over that slot's record.");

        // Renamed onto another slot's name: the old record is set aside and the body earns into the new one. A failed save undoes it.
        var joined = Unique("Joined Name");
        var joinedHolder = new WGContractHolder(user, joined);
        await db.SetContractStandingAsync(user.UserId, joined, Contractor, 400, -1, 0, 400);
        Action? undo = null;
        await server.WaitPost(() =>
        {
            var slots = new System.Collections.Generic.Dictionary<int, ICharacterProfile> { [0] = Profile(newName), [1] = Profile(joined) };
            undo = contracts.ProfileSaved(user, 0, slots, Profile(joined));
        });
        await Loaded(pair, contracts, joinedHolder);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.HolderOf(mob), Is.EqualTo(joinedHolder), "The body did not go on as the slot's new name.");
            Assert.That(contracts.Standing(joinedHolder, Contractor), Is.EqualTo(400), "The shared record was not read in.");
            contracts.GrantStanding(mob, Contractor, 100);
            Assert.That(contracts.Standing(joinedHolder, Contractor), Is.EqualTo(500), "What the body earned went to the set-aside record.");

            Assert.That(undo, Is.Not.Null);
            undo!();
            Assert.That(contracts.HolderOf(mob), Is.EqualTo(renamed), "A failed save did not bring the body back to its name.");
            Assert.That(contracts.Standing(renamed, Contractor), Is.EqualTo(1000), "A failed save did not bring the record back.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A rename during a read drops the read and redoes it under the new name.</summary>
    [Test]
    public async Task RenamesDuringLoadingLand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        var oldName = Unique("Loading Name");
        var newName = Unique("Loaded Name");
        await db.SetContractStandingAsync(user.UserId, oldName, Contractor, 700, -1, 0, 700);

        await server.WaitPost(() =>
        {
            var old = new WGContractHolder(user, oldName);
            contracts.EnsureLoaded(old);
            contracts.RenameCharacter(old, newName);
        });

        var renamed = new WGContractHolder(user, newName);
        await Loaded(pair, contracts, renamed);
        await server.WaitAssertion(() =>
            Assert.That(contracts.Standing(renamed, Contractor), Is.EqualTo(700), "A rename during loading lost the stored standing."));
        await pair.CleanReturnAsync();
    }

    /// <summary>Deleting sets the record aside unless another slot still has the name.</summary>
    [Test]
    public async Task DeletionsSetTheRecordAside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        var name = Unique("Deleted Hand");
        var shared = Unique("Twin Name");
        await db.SetContractStandingAsync(user.UserId, name, Contractor, 1200, -1, 0, 1200);
        await db.SetContractStandingAsync(user.UserId, shared, Contractor, 400, -1, 0, 400);

        await server.WaitPost(() =>
        {
            var slots = new System.Collections.Generic.Dictionary<int, ICharacterProfile>
            {
                [0] = Profile(name), [1] = Profile(shared), [2] = Profile(shared),
            };
            contracts.CharacterDeleted(user, 0, slots);
            contracts.CharacterDeleted(user, 1, slots);
        });

        for (var i = 0; i < 60 && (await db.GetContractStandingAsync(user.UserId, name)).Count > 0; i++)
        {
            await pair.RunTicksSync(5);
        }

        Assert.That(await db.GetContractStandingAsync(user.UserId, name), Is.Empty, "A new character of the deleted one's name would inherit it.");
        Assert.That((await db.GetContractStandingAsync(user.UserId, shared)).Single().Points, Is.EqualTo(400),
            "Deleting one of two slots sharing a name took the other's record.");
        Assert.That(WGContractSystem.SetAsideName(new string('x', 40)).Length, Is.LessThanOrEqualTo(64), "A set-aside name runs past the column.");
        Assert.That(WGContractSystem.ShownName(WGContractSystem.SetAsideName(name)), Is.EqualTo(name), "Players would see a set-aside record's mark.");
        Assert.That(WGContractSystem.ShownName(name), Is.EqualTo(name));
        await pair.CleanReturnAsync();
    }
}
