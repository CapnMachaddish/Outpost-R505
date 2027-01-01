#nullable enable
using System.Linq;
using System.Reflection;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.Bank;
using Content.Server._WG.Augments;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.ProfileSaves;
using Content.Server._WG.Shipyard;
using Content.Server.Database;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs.Components;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.CyborgModules;

/// <summary>Changes to a character's modules while a contract payment is on its way, and ones the database refuses.</summary>
public sealed partial class CyborgModuleOwnershipTest
{
    private const string Lost = "wg-cyborg-modules-lost";

    /// <summary>A gift, a loss and staff taking one, all asked for during a payment, leave the payment as it was made.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task PendingPaymentIsKeptTest(bool online)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var start = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(200000).WithCyborgModules([Cable, Jetpack], [Cable, Jetpack]);
        var owner = online ? bench.Owner : await NewPlayer(db, start);
        if (online)
            await bench.Set(start);

        var other = await NewPlayer(db, start.WithBankBalance(0));
        Task<bool> payment = default!, given = default!, taken = default!;
        Task lost = default!;
        await pair.Server.WaitAssertion(() =>
        {
            var release = new TaskCompletionSource();
            _ = Writes(db).Run(owner.User, () => release.Task);
            try
            {
                payment = pair.Server.System<BankSystem>().PayVipers([
                    new WGVgPayment(owner.User, Slot, -1000, 200000),
                    new WGVgPayment(other.User, Slot, 1000, 0),
                ], true);
                given = bench.Modules.Give(owner, Surgery, true);
                lost = bench.Modules.Lose(owner, [Cable], Lost);
                taken = bench.Modules.Take(owner, Jetpack, 5000);
                Assert.That(payment.IsCompleted || given.IsCompleted || lost.IsCompleted || taken.IsCompleted, Is.False);
            }
            finally
            {
                release.SetResult();
            }
        });
        await PoolManager.WaitUntil(pair.Server, () => payment.IsCompleted && given.IsCompleted && lost.IsCompleted && taken.IsCompleted, maxTicks: 300);
        Assert.That(await payment && await given && await taken, Is.True);

        var stored = await InDatabase(db, owner);
        Assert.Multiple(() =>
        {
            Assert.That(stored.BankBalance, Is.EqualTo(200000 - 1000 - 100000 + 5000));
            Assert.That(stored.CyborgModules, Is.EqualTo(new[] { Surgery }));
            if (online)
                Assert.That(bench.Stored().BankBalance, Is.EqualTo(stored.BankBalance));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A gift whose save fails after it waited for a payment is taken back, the payment isn't, and it can be given again.</summary>
    [Test]
    public async Task FailedGiftAfterPaymentTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var start = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(60000);
        await bench.Set(start);
        var other = await NewPlayer(db, start.WithBankBalance(0));

        await using var broken = new BrokenDatabase(pair, db);
        Task<bool> payment = default!, given = default!;
        await pair.Server.WaitPost(() =>
        {
            var release = new TaskCompletionSource();
            _ = Writes(db).Run(bench.Owner.User, () => release.Task);
            payment = pair.Server.System<BankSystem>().PayVipers([
                new WGVgPayment(bench.Owner.User, Slot, -1000, 60000),
                new WGVgPayment(other.User, Slot, 1000, 0),
            ], true);
            given = bench.Modules.Give(bench.Owner, Cable, true);
            // The payment is saved, and the gift after it is not.
            _ = Writes(db).Run(bench.Owner.User, () =>
            {
                broken.Break();
                return Task.CompletedTask;
            });
            release.SetResult();
        });
        await PoolManager.WaitUntil(pair.Server, () => payment.IsCompleted && given.IsCompleted, maxTicks: 300);
        await pair.Server.WaitPost(broken.Mend);
        Assert.That(await payment, Is.True);
        Assert.That(await given, Is.False);
        Assert.That(bench.Stored().BankBalance, Is.EqualTo(59000));
        Assert.That(bench.Stored().CyborgModules, Is.Empty, "A gift that wasn't saved is still there.");

        Assert.That(await bench.Run(() => bench.Modules.Give(bench.Owner, Cable, true)), Is.True);
        Assert.That((await InDatabase(db, bench.Owner)).BankBalance, Is.EqualTo(34000));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A loss that can't be saved holds until it is: the module can't be sold meanwhile, and is taken once. One bought after
    /// that is kept.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task FailedLossIsKeptTest(bool online)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var start = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(30000).WithCyborgModules([Cable, Surgery], [Cable, Surgery]);
        var owner = online ? bench.Owner : await NewPlayer(db, start);
        if (online)
            await bench.Set(start);

        await using (var broken = new BrokenDatabase(pair, db))
        {
            await pair.Server.WaitPost(broken.Break);
            await bench.Run(() => bench.Modules.Lose(owner, [Cable], Lost));
            await bench.Run(bench.Modules.SaveAll);
            await pair.Server.WaitPost(broken.Mend);
        }

        Assert.That((await InDatabase(db, owner)).CyborgModules, Does.Contain(Cable), "Precondition: the loss wasn't saved.");
        if (online)
        {
            await bench.Send(bench.Stored().WithCyborgModuleDraft([Surgery], [], [Cable]));
            Assert.That(bench.Stored().BankBalance, Is.EqualTo(30000), "A lost module was paid out.");
        }

        await bench.Run(bench.Modules.SaveAll);
        Assert.That((await InDatabase(db, owner)).CyborgModules, Is.EqualTo(new[] { Surgery }), "The loss was forgotten.");

        Assert.That(await bench.Run(() => bench.Modules.Give(owner, Cable, true)), Is.True);
        await bench.Run(bench.Modules.SaveAll);
        Assert.That((await InDatabase(db, owner)).CyborgModules, Is.EquivalentTo(new[] { Cable, Surgery }), "The same loss was taken twice.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A change for a player who just left goes on from a save of theirs that isn't done yet.</summary>
    [Test]
    public async Task SaveInFlightIsKeptTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var start = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(60000);
        var owner = await NewPlayer(db, start);

        Task<bool> given = default!;
        await pair.Server.WaitPost(() =>
        {
            var release = new TaskCompletionSource();
            _ = Writes(db).Run(owner.User, () => release.Task);
            _ = db.SaveCharacterSlotAsync(owner.User, start.WithBankBalance(50000), Slot);
            given = bench.Modules.Give(owner, Cable, true);
            release.SetResult();
        });
        await PoolManager.WaitUntil(pair.Server, () => given.IsCompleted, maxTicks: 300);
        Assert.That(await given, Is.True);

        var stored = await InDatabase(db, owner);
        Assert.That(stored.CyborgModules, Is.EqualTo(new[] { Cable }));
        Assert.That(stored.BankBalance, Is.EqualTo(25000), "The save before it was undone.");
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI's module in another cyborg of its own isn't lost when the ship under that one is sold.</summary>
    [Test]
    public async Task OtherCyborgSoldTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var entMan = pair.Server.EntMan;
        var ai = await SpawnShipAi(pair, bench);
        EntityUid other = default;
        await pair.Server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var brain = entMan.GetComponent<WGAiRemoteLinkComponent>(ai.Borg).Ai;
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(ai.Borg);
            other = entMan.SpawnAttachedTo(ShipCyborg, new EntityCoordinates(bench.Grid, 4.5f, 1.5f));
            entMan.EnsureComponent<WGAiRemoteLinkComponent>(other).Ai = brain;
            containers.TryRemoveFromContainer(ai.Modules[Cable], force: true);
            Assert.That(containers.Insert(ai.Modules[Cable], entMan.GetComponent<BorgChassisComponent>(other).ModuleContainer, force: true));

            // The cyborg they were fitted to is off the ship.
            var map = entMan.GetComponent<TransformComponent>(bench.Grid).MapUid!.Value;
            entMan.System<SharedTransformSystem>().SetCoordinates(ai.Borg, new EntityCoordinates(map, 100, 100));
            var sold = new ShipSoldEvent(bench.Grid, ai.Core, bench.Grid, 0);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sold);
            entMan.DeleteEntity(other);
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EquivalentTo(new[] { Cable, Surgery }));
        await bench.Clean(ai.Borg, ai.Core);
        await pair.CleanReturnAsync();
    }

    /// <summary>A player who isn't here, with one character.</summary>
    private static async Task<WGAugmentOwner> NewPlayer(IServerDbManager db, HumanoidCharacterProfile profile)
    {
        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, profile, default);
        return new WGAugmentOwner(user, Slot);
    }

    private static async Task<HumanoidCharacterProfile> InDatabase(IServerDbManager db, WGAugmentOwner owner)
    {
        return (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(owner.User, default))!.Characters[Slot];
    }

    private static FieldInfo Field(string name) => typeof(ServerDbManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static WGUserWriteQueue Writes(IServerDbManager db) => (WGUserWriteQueue) Field("_wgProfileWrites").GetValue(db)!;

    /// <summary>A database with no characters table to put in place of the real one, so every read and save of a profile fails.</summary>
    private sealed class BrokenDatabase : IAsyncDisposable
    {
        private readonly TestPair _pair;
        private readonly IServerDbManager _db;
        private readonly object? _real;
        private readonly ServerDbSqlite _empty;
        private readonly SqliteConnection _connection = new("Data Source=:memory:");
        private readonly LogLevel? _failureLevel;

        public BrokenDatabase(TestPair pair, IServerDbManager db)
        {
            _pair = pair;
            _db = db;
            _real = Field("_db").GetValue(db);
            _connection.Open();
            var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(_connection).Options;
            _empty = new ServerDbSqlite(() => options,
                true,
                pair.Server.ResolveDependency<IConfigurationManager>(),
                true,
                pair.Server.ResolveDependency<ILogManager>().GetSawmill("db.ops"));
            using var drop = _connection.CreateCommand();
            drop.CommandText = "PRAGMA foreign_keys = OFF; DROP TABLE profile; DROP TABLE preference;";
            drop.ExecuteNonQuery();
            // The failures are logged as errors.
            _failureLevel = pair.ServerLogHandler.FailureLevel;
            pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        }

        public void Break() => Field("_db").SetValue(_db, _empty);

        public void Mend() => Field("_db").SetValue(_db, _real);

        public async ValueTask DisposeAsync()
        {
            await _pair.Server.WaitPost(Mend);
            _pair.ServerLogHandler.FailureLevel = _failureLevel;
            await _connection.DisposeAsync();
        }
    }
}
