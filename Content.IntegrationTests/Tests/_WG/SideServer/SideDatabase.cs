#nullable enable
using System.Threading;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.SideServer;

/// <summary>
/// One database with two servers on it, each with its own database layer. SQLite as a rule. With WG_TEST_PG set to the
/// connection string of a throwaway Postgres, the same tests run there, in a database made and dropped for each.
/// </summary>
public sealed class SideDatabase : IAsyncDisposable
{
    public const int Lapse = 60;

    private readonly RobustIntegrationTest.ServerIntegrationInstance _server;
    private readonly SqliteConnection? _keeper;
    private readonly string? _postgres;
    private readonly string _connection;

    public ServerDbBase Main = default!;
    public ServerDbBase Side = default!;

    public static bool OnPostgres => Environment.GetEnvironmentVariable("WG_TEST_PG") is { Length: > 0 };

    private SideDatabase(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        _server = server;
        var name = $"wgside_{Guid.NewGuid():N}";
        if (OnPostgres)
        {
            _postgres = Environment.GetEnvironmentVariable("WG_TEST_PG")!;
            Execute(_postgres, $"CREATE DATABASE {name}");
            _connection = new NpgsqlConnectionStringBuilder(_postgres) { Database = name, Pooling = false }.ConnectionString;
            return;
        }

        _connection = $"Data Source={name};Mode=Memory;Cache=Shared;Default Timeout=30";
        _keeper = new SqliteConnection(_connection);
        _keeper.Open();
    }

    /// <summary>Two servers at work on a new database: the main one, and a side server with the given money.</summary>
    public static async Task<SideDatabase> Create(RobustIntegrationTest.ServerIntegrationInstance server, WGPurse purse = WGPurse.Bank)
    {
        var db = new SideDatabase(server);
        db.Main = await db.Open("main", WGSideRole.Main);
        db.Side = await db.Open("side", WGSideRole.Side, purse);
        return db;
    }

    /// <summary>Another run of a server, or a server with the database to itself when it has no role.</summary>
    public async Task<ServerDbBase> Open(string name, WGSideRole role, WGPurse purse = WGPurse.Bank, bool register = true)
    {
        var cfg = _server.ResolveDependency<IConfigurationManager>();
        var log = _server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var guard = role == WGSideRole.Side ? new WGSideWriteGuard() : null;
        ServerDbBase db;
        if (_postgres != null)
        {
            var options = new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql(_connection);
            if (guard != null)
                options.AddInterceptors(guard);
            db = new ServerDbPostgres(options.Options, _connection, cfg, log, log);
        }
        else
        {
            db = new ServerDbSqlite(() =>
            {
                var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(_connection);
                if (guard != null)
                    options.AddInterceptors(guard);
                return options.Options;
            }, false, cfg, false, log);
        }

        var (row, _) = await db.AddOrGetServer(name);
        if (role == WGSideRole.Off)
            return db;

        db.WGSide = new WGSideIdentity(role, row.Id, Guid.NewGuid(), Lapse) { Purse = purse };
        if (guard != null)
            guard.Armed = true;
        if (register)
            Assert.That(await db.WGRegisterSide(), Is.True);
        return db;
    }

    /// <summary>What a server that stopped answering looks like once its time is up.</summary>
    public Task Crash(ServerDbBase server) =>
        Sql($"UPDATE wolfgate_side_server SET alive_until = '2020-01-01 00:00:00{(_postgres != null ? "+00" : "")}' WHERE server_id = {server.WGSide!.ServerId}");

    public async Task Sql(string sql)
    {
        if (_postgres != null)
            Execute(_connection, sql);
        else
        {
            await using var command = _keeper!.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }
    }

    public async Task<long> Number(string sql)
    {
        object? value;
        if (_postgres != null)
        {
            await using var connection = new NpgsqlConnection(_connection);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            value = await command.ExecuteScalarAsync();
        }
        else
        {
            await using var command = _keeper!.CreateCommand();
            command.CommandText = sql;
            value = await command.ExecuteScalarAsync();
        }

        return value is null or DBNull ? 0 : Convert.ToInt64(value);
    }

    /// <summary>What is in a character's bank, past anything a server makes of it.</summary>
    public Task<long> Bank(int slot = 0) => Number($"SELECT bank_balance FROM profile WHERE slot = {slot}");

    public Task<long> Total() => Number("SELECT SUM(total) FROM wolfgate_side_total");
    public Task<long> Wallet() => Number("SELECT SUM(balance) FROM wolfgate_side_wallet");
    public Task<long> Mail() => Number("SELECT SUM(amount) FROM wolfgate_side_mail");

    /// <summary>A new account, held by nobody, with one character and this much in the bank.</summary>
    public async Task<NetUserId> Account(int bank)
    {
        var user = new NetUserId(Guid.NewGuid());
        await Main.InitPrefsAsync(user, new HumanoidCharacterProfile { Name = "Ada Lark" }.WithBankBalance(bank));
        return user;
    }

    public static async Task<HumanoidCharacterProfile> Load(ServerDbBase server, NetUserId user, int slot = 0)
    {
        return (HumanoidCharacterProfile) (await server.GetPlayerPreferencesAsync(user))!.Characters[slot];
    }

    private static void Execute(string connection, string sql)
    {
        using var open = new NpgsqlConnection(connection);
        open.Open();
        using var command = new NpgsqlCommand(sql, open);
        command.ExecuteNonQuery();
    }

    public async ValueTask DisposeAsync()
    {
        if (_keeper != null)
            await _keeper.DisposeAsync();
        if (_postgres == null)
            return;

        Main?.Shutdown();
        Side?.Shutdown();
        Execute(_postgres, $"DROP DATABASE {new NpgsqlConnectionStringBuilder(_connection).Database} WITH (FORCE)");
    }
}
