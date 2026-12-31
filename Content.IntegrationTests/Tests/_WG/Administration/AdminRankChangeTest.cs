#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.Administration.UI;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._WG.Administration;

/// <summary>Someone who may edit permissions can only hand out ranks whose flags they hold themselves.</summary>
[TestFixture]
public sealed class AdminRankChangeTest
{
    private const int MaxWaitTicks = 120;

    [Test]
    public async Task ARankAboveOnesOwnFlagsIsNotSaved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, Fresh = true });
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var admins = server.ResolveDependency<IAdminManager>();
        var userId = pair.Client.Session!.UserId;
        var session = server.PlayerMan.GetSessionById(userId);

        await db.AddAdminRankAsync(Rank("High", "HOST"));
        await db.AddAdminRankAsync(Rank("Low", "PERMISSIONS"));
        var (_, ranks) = await db.GetAllAdminAndRanksAsync();
        var high = ranks.Single(rank => rank.Name == "High").Id;
        var low = ranks.Single(rank => rank.Name == "Low").Id;
        await db.AddAdminAsync(new Admin
        {
            UserId = userId.UserId,
            Flags = new List<AdminFlag> { new() { Flag = "PERMISSIONS" } },
        });

        // The local test client is otherwise promoted to host with every flag.
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false);
            admins.ReloadAdmin(session);
        });
        for (var i = 0; i < MaxWaitTicks && admins.HasAdminFlag(session, AdminFlags.Host); i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(admins.HasAdminFlag(session, AdminFlags.Permissions));
        Assert.That(admins.HasAdminFlag(session, AdminFlags.Host), Is.False);

        // The refusal is logged as a warning, which would fail the test otherwise.
        pair.ServerLogHandler.FailureLevel = LogLevel.Error;
        PermissionsEui eui = default!;
        await server.WaitPost(() =>
        {
            eui = new PermissionsEui();
            server.ResolveDependency<EuiManager>().OpenEui(eui, session);
            eui.HandleMessage(Update("High", high));
        });
        await pair.RunTicksSync(30);
        var refused = await db.GetAdminDataForAsync(userId);

        await server.WaitPost(() => eui.HandleMessage(Update("Low", low)));
        Admin? changed = null;
        for (var i = 0; i < MaxWaitTicks && changed?.AdminRankId != low; i++)
        {
            await pair.RunTicksSync(1);
            changed = await db.GetAdminDataForAsync(userId);
        }

        Assert.Multiple(() =>
        {
            Assert.That(refused?.AdminRankId, Is.Null, "A rank above one's own flags isn't saved.");
            Assert.That(refused?.Title, Is.Null, "Nothing else of a refused change is saved either.");
            Assert.That(changed?.AdminRankId, Is.EqualTo(low), "A rank within one's own flags is saved.");
            Assert.That(admins.HasAdminFlag(session, AdminFlags.Host), Is.False);
        });

        await pair.CleanReturnAsync();
        return;

        PermissionsEuiMsg.UpdateAdmin Update(string title, int rank)
        {
            return new PermissionsEuiMsg.UpdateAdmin { UserId = userId, Title = title, PosFlags = AdminFlags.Permissions, RankId = rank };
        }
    }

    private static AdminRank Rank(string name, string flag)
    {
        return new AdminRank { Name = name, ShortName = name, Flags = new List<AdminRankFlag> { new() { Flag = flag } } };
    }
}
