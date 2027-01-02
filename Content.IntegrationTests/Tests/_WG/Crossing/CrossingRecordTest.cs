#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.SideServer;
using Content.Server.Database;
using Content.Server._WG.SideServer;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Crossing;

/// <summary>Somebody walks from one server to the other. At any moment they are in one place, whichever server dies.</summary>
[TestFixture]
public sealed class CrossingRecordTest
{
    private static WolfgateCrossing Crossing(NetUserId user, Guid body) => new()
    {
        Id = Guid.NewGuid(), UserId = user.UserId, ProfileId = 1, Planet = "WGSurfaceMerak", Body = body, Data = new byte[] { 1, 2, 3 },
    };

    [Test]
    public async Task OnlyWhoeverHoldsAnAccountSendsItOver()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(0);
        Assert.That(await db.Side.WGLeaveFor(Crossing(user, Guid.NewGuid())), Is.False, "the account isn't here");
        Assert.That(await db.Main.WGFindArrival(user), Is.Null);

        Assert.That((await db.Side.WGClaimAccount(user)).Held);
        var left = Crossing(user, Guid.NewGuid());
        Assert.That(await db.Side.WGLeaveFor(left), Is.True);
        Assert.That(await db.Side.WGLeaveFor(Crossing(user, Guid.NewGuid())), Is.False, "nobody is on their way twice");
        var found = await db.Main.WGFindArrival(user);
        Assert.That((found?.Id, found?.Planet), Is.EqualTo((left.Id, "WGSurfaceMerak")));
        Assert.That(found!.Data, Is.EqualTo(left.Data));
        Assert.That(await db.Side.WGInNoFile(), Is.EquivalentTo(new[] { left.Body }), "files from before that have a body that left");

        // Rounds end there, so there is nothing more to keep of them.
        Assert.That(await db.Main.WGArrive(left.Id, settled: true), Is.True);
        Assert.That(await db.Main.WGArrive(left.Id, settled: true), Is.True, "whoever missed the answer gets it again");
        Assert.That(await db.Side.WGArrive(left.Id, settled: true), Is.False, "once");
        Assert.That((await db.Side.WGHasLeft(left.Id), await db.Side.WGHasLeft(Guid.NewGuid())), Is.EqualTo((true, false)), "they have left, though they have arrived since");
        Assert.That(await db.Main.WGFindArrival(user), Is.Null);
        await pair.CleanReturnAsync();
    }

    /// <summary>The server they came to dies before they were in any of its files. The next run has them, and after that no more.</summary>
    [Test]
    public async Task ACrashAfterArrivingCostsNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(0);
        await db.Main.WGClaimAccount(user);
        var left = Crossing(user, Guid.NewGuid());
        Assert.That(await db.Main.WGLeaveFor(left), Is.True);
        Assert.That(await db.Side.WGArrive(left.Id, settled: false), Is.True);
        Assert.That(await db.Side.WGFindArrival(user), Is.Null, "they are here");

        await db.Crash(db.Side);
        var next = await db.Open("side", WGSideRole.Side);
        Assert.That((await next.WGFindArrival(user))?.Id, Is.EqualTo(left.Id), "nothing of them was saved");
        Assert.That(await db.Main.WGFindArrival(user), Is.Null, "they have left the first server for good");
        Assert.That(await next.WGArrive(left.Id, settled: false), Is.True);
        Assert.That(await next.WGInNoFile(), Does.Contain(left.Body), "not yet");
        await next.WGSettle(new Dictionary<Guid, WGJourneyEnd> { [left.Id] = WGJourneyEnd.InFile });
        Assert.That(await next.WGInNoFile(), Is.Empty);
        await db.Crash(next);
        var last = await db.Open("side", WGSideRole.Side);
        Assert.That(await last.WGFindArrival(user), Is.Null, "a file has them now");
        Assert.That(await last.WGInNoFile(), Is.Empty);
        await pair.CleanReturnAsync();
    }

    /// <summary>They die before they were in a file. Nobody unpacks them again, and an older file doesn't have them either.</summary>
    [Test]
    public async Task WhoeverIsNoMoreStaysThatWay()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(0);
        await db.Main.WGClaimAccount(user);
        var left = Crossing(user, Guid.NewGuid());
        Assert.That(await db.Main.WGLeaveFor(left), Is.True);
        Assert.That(await db.Side.WGArrive(left.Id, settled: false), Is.True);
        await db.Side.WGSettle(new Dictionary<Guid, WGJourneyEnd> { [left.Id] = WGJourneyEnd.NoMore });

        await db.Crash(db.Side);
        var next = await db.Open("side", WGSideRole.Side);
        Assert.That(await next.WGFindArrival(user), Is.Null);
        Assert.That(await next.WGInNoFile(), Does.Contain(left.Body));
        await pair.CleanReturnAsync();
    }

    /// <summary>The round ends on the server they came to, and no file of it could be written.</summary>
    [Test]
    public async Task WhoeverTheRoundTookIsUnpackedAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(0);
        await db.Main.WGClaimAccount(user);
        var left = Crossing(user, Guid.NewGuid());
        Assert.That(await db.Main.WGLeaveFor(left), Is.True);
        Assert.That(await db.Side.WGArrive(left.Id, settled: false), Is.True);
        await db.Side.WGSettle(new Dictionary<Guid, WGJourneyEnd> { [left.Id] = WGJourneyEnd.Again });
        Assert.That((await db.Side.WGFindArrival(user))?.Id, Is.EqualTo(left.Id), "on the same run");
        Assert.That(await db.Main.WGFindArrival(user), Is.Null, "and not where they came from");
        Assert.That(await db.Side.WGInNoFile(), Does.Contain(left.Body));
        Assert.That(await db.Side.WGArrive(left.Id, settled: false), Is.True);
        await pair.CleanReturnAsync();
    }

    /// <summary>What is written down late about one journey says nothing about the next one of the same body.</summary>
    [Test]
    public async Task ALateNoteIsAboutItsOwnJourney()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(0);
        await db.Side.WGClaimAccount(user);
        var (first, second) = (Crossing(user, Guid.NewGuid()), Crossing(user, Guid.NewGuid()));
        second.Body = first.Body;
        Assert.That(await db.Side.WGLeaveFor(first), Is.True);
        Assert.That(await db.Side.WGArrive(first.Id, settled: false), Is.True, "they turned round");
        Assert.That(await db.Side.WGLeaveFor(second), Is.True);
        Assert.That(await db.Side.WGArrive(second.Id, settled: false), Is.True, "and once more");
        await db.Side.WGSettle(new Dictionary<Guid, WGJourneyEnd> { [first.Id] = WGJourneyEnd.InFile });
        Assert.That(await db.Side.WGInNoFile(), Does.Contain(first.Body), "no file has them since");

        await db.Crash(db.Side);
        var next = await db.Open("side", WGSideRole.Side);
        Assert.That((await next.WGFindArrival(user))?.Id, Is.EqualTo(second.Id));
        await pair.CleanReturnAsync();
    }

    /// <summary>Their game never got to the other server, and they come back to this one.</summary>
    [Test]
    public async Task WhoeverTurnsRoundIsUnpackedAtHome()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(0);
        await db.Side.WGClaimAccount(user);
        var left = Crossing(user, Guid.NewGuid());
        Assert.That(await db.Side.WGLeaveFor(left), Is.True);
        Assert.That((await db.Side.WGFindArrival(user))?.Id, Is.EqualTo(left.Id));
        Assert.That(await db.Side.WGArrive(left.Id, settled: false), Is.True);
        Assert.That(await db.Main.WGFindArrival(user), Is.Null, "and the other server has nobody to wait for");
        Assert.That(await db.Main.WGArrive(left.Id, settled: true), Is.False);


        // They go again. What was open of the first time is over with that.
        Assert.That(await db.Side.WGLeaveFor(Crossing(user, left.Body)), Is.True);
        Assert.That((await db.Main.WGFindArrival(user))?.Id, Is.Not.Null.And.Not.EqualTo(left.Id));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThereIsRoomUntilThereIsNone()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        Assert.That((await db.Side.WGLookOver()).HasRoom, Is.False, "it hasn't said how many it takes");
        await db.Main.WGSetRoom(79, 80, "ss14://example.com:1212");
        var there = await db.Side.WGLookOver();
        Assert.That((there.HasRoom, there.Address), Is.EqualTo((true, "ss14://example.com:1212")));

        // Somebody on their way has the last place, for two minutes.
        var user = await db.Account(0);
        await db.Side.WGClaimAccount(user);
        Assert.That(await db.Side.WGLeaveFor(Crossing(user, Guid.NewGuid())), Is.True);
        Assert.That((await db.Side.WGLookOver()).HasRoom, Is.False);
        await db.Sql($"UPDATE wolfgate_crossing SET left_at = '2020-01-01 00:00:00{(SideDatabase.OnPostgres ? "+00" : "")}'");
        Assert.That((await db.Side.WGLookOver()).HasRoom, Is.True);

        await db.Main.WGSetRoom(80, 80, null);
        Assert.That((await db.Side.WGLookOver()).HasRoom, Is.False);
        await db.Crash(db.Main);
        await db.Main.WGSetRoom(0, 80, null);
        Assert.That((await db.Side.WGLookOver()).Up, Is.False, "nobody goes to a server that is down");
        await pair.CleanReturnAsync();
    }
}
