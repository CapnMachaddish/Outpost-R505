using System.Data.Common;
using System.Linq;
using System.Threading;
using Content.Server.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Robust.Shared.Configuration;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>A body saved over an entry just as that is shared, or the other way around: neither goes by what it read before.</summary>
[TestFixture]
public sealed class BodyRigRaceTest
{
    private const string First = "1111111111111111111111111111111111111111111111111111111111111111";
    private const string Second = "2222222222222222222222222222222222222222222222222222222222222222";
    private static readonly byte[] Data = { 1, 2, 3 };

    /// <summary>Runs something once, right before an entry of a library is written.</summary>
    private sealed class Meanwhile : DbCommandInterceptor
    {
        public string Sql;

        private void Run(DbCommand command)
        {
            if (Sql is not { } sql || !command.CommandText.TrimStart().StartsWith("UPDATE \"wolfgate_body_rig_entry\""))
                return;

            Sql = null;
            using var other = command.Connection!.CreateCommand();
            other.Transaction = command.Transaction;
            other.CommandText = sql;
            Assert.That(other.ExecuteNonQuery(), Is.EqualTo(1), "The other write went through.");
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Run(command);
            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Run(command);
            return new ValueTask<InterceptionResult<int>>(result);
        }
    }

    [Test]
    public async Task SharingAndSavingDontMeet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var meanwhile = new Meanwhile();
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        builder.UseSqlite(connection);
        builder.AddInterceptors(meanwhile);
        var db = new ServerDbSqlite(() => builder.Options, true, pair.Server.ResolveDependency<IConfigurationManager>(), true,
            pair.Server.ResolveDependency<ILogManager>().GetSawmill("db.ops"));
        var user = Guid.NewGuid();
        var made = (await db.SaveBodyRigAsync(user, 0, "One", First, Data, 8)).Entry!;
        Assert.That((await db.SaveBodyRigAsync(user, 0, "Two", Second, Data, 8)).Error, Is.Null, "The other body is stored.");
        async Task<WolfgateBodyRigEntry> Entry() => (await db.GetBodyRigsAsync(user)).Single(row => row.Id == made.Id);

        // Shared after the save read that it wasn't.
        meanwhile.Sql = $"UPDATE wolfgate_body_rig_entry SET published_at = '2026-12-30 00:00:00' WHERE wolfgate_body_rig_entry_id = {made.Id}";
        Assert.That((await db.SaveBodyRigAsync(user, made.Id, "One", Second, Data, 8, unshare: true)).Error, Is.Null, "It is saved over.");
        Assert.That(meanwhile.Sql, Is.Null, "Something came between.");
        Assert.That(((await Entry()).BodyHash, (await Entry()).PublishedAt), Is.EqualTo((Second, (DateTime?) null)), "What can't be shared isn't.");

        // Saved over after the sharing read which body it had.
        Assert.That((await db.SaveBodyRigAsync(user, made.Id, "One", First, Data, 8)).Error, Is.Null, "It is back.");
        meanwhile.Sql = $"UPDATE wolfgate_body_rig_entry SET body_hash = '{Second}' WHERE wolfgate_body_rig_entry_id = {made.Id}";
        var shared = await db.SetBodyRigPublishedAsync(user, made.Id, true, First);
        Assert.That(meanwhile.Sql, Is.Null, "Something came between.");
        Assert.That(shared.Error, Is.EqualTo("wg-body-rig-error-missing"), "It isn't the body that was looked at.");
        Assert.That((await Entry()).PublishedAt, Is.Null, "It isn't shared.");
        Assert.That((await db.SetBodyRigPublishedAsync(user, made.Id, true, Second, Data.Length - 1)).Error, Is.EqualTo("wg-body-rig-error-share-size"), "It is too large.");
        Assert.That((await Entry()).PublishedAt, Is.Null, "It isn't shared then.");
        Assert.That((await db.SetBodyRigPublishedAsync(user, made.Id, true, Second, Data.Length)).Hash, Is.EqualTo(Second), "This one is.");
        Assert.That((await Entry()).PublishedAt, Is.Not.Null, "It is shared.");
        Assert.That((await db.SetBodyRigPublishedAsync(user, made.Id, false)).Hash, Is.EqualTo(Second), "It is taken back.");
        Assert.That((await Entry()).PublishedAt, Is.Null, "It is shared no more.");
        await pair.CleanReturnAsync();
    }
}
