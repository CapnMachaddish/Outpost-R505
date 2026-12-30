#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Players.JobWhitelist;
using Content.Shared.CCVar;
using Moq;
using NUnit.Framework;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;

namespace Content.Tests._WG.PlayerPanel;

/// <summary>What the server remembers of the global whitelist is what the database has, whatever order the answers come in.</summary>
[TestFixture]
[TestOf(typeof(JobWhitelistManager))]
public sealed class GlobalWhitelistOrderTest
{
    private static readonly NetUserId Player = new(Guid.Parse("5a1cf0f0-8a1e-4b6e-9f5e-0d6a2c1b7e11"));

    [Test]
    public async Task ARemovalDuringAGrantWins()
    {
        var file = new StoredWhitelist();
        var manager = Manager(file);

        // The grant's reads get their answer late, with what was true when it was asked.
        var late = new TaskCompletionSource();
        file.BeforeAnswer = late.Task;
        var grant = manager.WGSetGlobalWhitelist(Player, true);
        manager.RemoveGlobalWhitelist(Player);
        late.SetResult();
        await grant;

        Assert.That(file.Has, Is.False);
        Assert.That(manager.IsGloballyWhitelisted(Player), Is.False);
    }

    [Test]
    public async Task AGrantDuringARemovalWins()
    {
        var file = new StoredWhitelist { Has = true };
        var manager = Manager(file);
        var late = new TaskCompletionSource();
        file.BeforeAnswer = late.Task;
        var removal = manager.WGSetGlobalWhitelist(Player, false);
        manager.AddGlobalWhitelist(Player);
        late.SetResult();
        await removal;

        Assert.That(file.Has, Is.True);
        Assert.That(manager.IsGloballyWhitelisted(Player), Is.True);
    }

    [Test]
    public async Task AFailedWriteLeavesNothingBehind()
    {
        var file = new StoredWhitelist { Fails = true };
        var manager = Manager(file);
        Assert.ThrowsAsync<InvalidOperationException>(() => manager.WGSetGlobalWhitelist(Player, true));
        Assert.That(manager.IsGloballyWhitelisted(Player), Is.False, "Nothing was stored.");

        file.StoresFirst = true;
        Assert.ThrowsAsync<InvalidOperationException>(() => manager.WGSetGlobalWhitelist(Player, true));
        Assert.That(manager.IsGloballyWhitelisted(Player), Is.True, "It was stored before the error.");

        file.Fails = false;
        Assert.That(await manager.WGSetGlobalWhitelist(Player, false), Is.True, "The next change isn't held up.");
        Assert.That(manager.IsGloballyWhitelisted(Player), Is.False);
    }

    /// <summary>A manager with only what the global whitelist needs.</summary>
    private static JobWhitelistManager Manager(StoredWhitelist file)
    {
        var db = new Mock<IServerDbManager>();
        db.Setup(d => d.GetWhitelistStatusAsync(Player)).Returns(() => file.Read());
        db.Setup(d => d.AddToWhitelistAsync(Player)).Returns(() => file.Write(true));
        db.Setup(d => d.RemoveFromWhitelistAsync(Player)).Returns(() => file.Write(false));
        var config = new Mock<IConfigurationManager>();
        config.Setup(c => c.GetCVar(CCVars.GameRoleWhitelist)).Returns(true);

        var manager = new JobWhitelistManager();
        Set("_db", db.Object);
        Set("_config", config.Object);
        Set("_player", new Mock<IPlayerManager>().Object);
        Set("_log", new Mock<ILogManager>().Object);
        Set("_globalWhitelists", new Dictionary<NetUserId, bool> { [Player] = file.Has });
        return manager;

        void Set(string name, object value)
        {
            var field = typeof(JobWhitelistManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"JobWhitelistManager has no field {name}.");
            field!.SetValue(manager, value);
        }
    }

    private sealed class StoredWhitelist
    {
        public bool Has;
        public bool Fails;
        public bool StoresFirst;
        public Task BeforeAnswer = Task.CompletedTask;

        public async Task<bool> Read()
        {
            var has = Has;
            await BeforeAnswer;
            return has;
        }

        public Task Write(bool on)
        {
            if (!Fails || StoresFirst)
                Has = on;

            return Fails ? Task.FromException(new InvalidOperationException("The test wants this to fail.")) : Task.CompletedTask;
        }
    }
}
