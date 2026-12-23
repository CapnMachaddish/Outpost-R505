#nullable enable
using Content.Client._WG.JoinQueue;
using Content.IntegrationTests.Pair;
using Content.Server._WG.JoinQueue;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Shared._WG.JoinQueue;
using Content.Shared.CCVar;
using Robust.Shared.Enums;
using ServerQueue = Content.Server._WG.JoinQueue.JoinQueueManager;

namespace Content.IntegrationTests.Tests._WG.JoinQueue;

/// <summary>A player who sits idle in the lobby of a full server is disconnected so that the one waiting gets in.</summary>
[TestFixture]
[TestOf(typeof(LobbyIdleSystem))]
public sealed class LobbyIdleTest
{
    /// <summary>Three seconds.</summary>
    private const float ShortLimit = 0.05f;

    [Test]
    public async Task IdlePlayerMakesRoomForTheQueue()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var cfg = server.CfgMan;
        var admins = server.ResolveDependency<IAdminManager>();
        var queue = server.ResolveDependency<ServerQueue>();
        var idle = server.System<LobbyIdleSystem>();
        var session = pair.Player!;
        var user = session.UserId;

        var cap = cfg.GetCVar(CCVars.SoftMaxPlayers);
        var adminsCount = cfg.GetCVar(CCVars.AdminsCountForMaxPlayers);
        // The local test client is an admin otherwise, and admins stay.
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.ConsoleLoginLocal, false);
            admins.ReloadAdmin(session);
        });
        await WaitFor(pair, () => idle.IdleFor(session) > TimeSpan.FromSeconds(1.5), "the idle clock to run");

        // Input in the lobby restarts the clock.
        await client.WaitPost(() => client.System<LobbyActivitySystem>().NoteInput());
        await WaitFor(pair, () => idle.IdleFor(session) < TimeSpan.FromSeconds(1), "the client to report activity");

        // Nobody waits, so nobody goes.
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, 1);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
            cfg.SetCVar(JoinQueueCVars.LobbyIdleMinutes, ShortLimit);
        });
        await WaitFor(pair, () => idle.IdleFor(session) > TimeSpan.FromSeconds(5), "the player to pass the limit");
        await server.WaitAssertion(() =>
        {
            Assert.That(session.Status, Is.EqualTo(SessionStatus.InGame), "An idle player was disconnected although nobody was waiting.");
            Assert.That(queue.SkipsQueue(user), Is.True);
        });

        var waiting = await server.AddDummySession();
        await WaitFor(pair, () => queue.IsWaiting(waiting.UserId), "the second player to wait in the queue");
        await WaitFor(pair, () => session.Status == SessionStatus.Disconnected, "the idle player to be disconnected");
        await WaitFor(pair, () => waiting.Status == SessionStatus.InGame, "the waiting player to be let in");
        await server.WaitAssertion(() => Assert.That(queue.SkipsQueue(user), Is.False, "The disconnected player could come back past the queue."));

        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, cap);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, adminsCount);
            cfg.SetCVar(CCVars.ConsoleLoginLocal, CCVars.ConsoleLoginLocal.DefaultValue);
            cfg.SetCVar(JoinQueueCVars.LobbyIdleMinutes, JoinQueueCVars.LobbyIdleMinutes.DefaultValue);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A player who comes back after giving up their slot waits, and is off the lobby's record: the round start would
    /// spawn them past the cap otherwise.
    /// </summary>
    [Test]
    public async Task ReturningPlayerWaitsOffTheLobbyRecord()
    {
        const string name = "integration_lobby_idler";
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var cfg = server.CfgMan;
        var queue = server.ResolveDependency<ServerQueue>();
        var ticker = server.System<GameTicker>();

        var cap = cfg.GetCVar(CCVars.SoftMaxPlayers);
        var adminsCount = cfg.GetCVar(CCVars.AdminsCountForMaxPlayers);
        var first = await server.AddDummySession(name);
        var user = first.UserId;
        await WaitFor(pair, () => ticker.PlayerGameStatuses.ContainsKey(user), "the player to reach the lobby");

        await server.WaitPost(() => queue.GiveUpSlot(user));
        await server.RemoveDummySession(first);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, 1);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
        });

        var second = await server.AddDummySession(name);
        Assert.That(second.UserId, Is.EqualTo(user));
        await WaitFor(pair, () => queue.IsWaiting(user), "the returning player to wait in the queue");
        await server.WaitAssertion(() => Assert.That(ticker.PlayerGameStatuses.ContainsKey(user), Is.False,
            "A player waiting in the queue is still on record as being in the lobby."));

        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, cap);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, adminsCount);
        });
        await WaitFor(pair, () => ticker.PlayerGameStatuses.ContainsKey(user), "the returning player to be let in");
        await pair.CleanReturnAsync();
    }

    /// <summary>Idle time is real time, so this waits for that and not for ticks.</summary>
    private static async Task WaitFor(TestPair pair, Func<bool> done, string what)
    {
        var met = false;
        for (var i = 0; i < 1000 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await Task.Delay(20);
            await pair.Server.WaitPost(() => met = done());
        }

        Assert.That(met, Is.True, $"Timed out waiting for {what}.");
    }
}
