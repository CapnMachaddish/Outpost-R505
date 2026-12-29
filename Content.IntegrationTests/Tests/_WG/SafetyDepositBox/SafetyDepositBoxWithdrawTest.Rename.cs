#nullable enable
using System.Linq;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Labels.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

public sealed partial class SafetyDepositBoxWithdrawTest
{
    /// <summary>A stored box takes the name its owner gives it and comes out with it; one that is out keeps its own.</summary>
    [Test]
    public async Task RenamedBoxComesOutWithItsName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var boxId = await bench.DepositBox();

        async Task<string?> Name() => (await bench.Db.GetSafetyDepositBox(boxId))!.Nickname;

        await bench.Send(new SafetyDepositRenameMessage(boxId, "  Medicine\n "));
        Assert.That(await Name(), Is.EqualTo("Medicine"), "The box didn't take its new name.");

        await bench.Send(new SafetyDepositRenameMessage(boxId, new string('a', SafetyDepositRenameMessage.MaxLength + 10)));
        Assert.That(await Name(), Has.Length.EqualTo(SafetyDepositRenameMessage.MaxLength), "The name is longer than allowed.");

        await bench.Send(new SafetyDepositRenameMessage(boxId, " "));
        Assert.That(await Name(), Is.Null, "An empty name didn't bring the default one back.");

        await bench.Send(new SafetyDepositRenameMessage(boxId, "Tools"));
        await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        var box = (await bench.BoxesInWorld(boxId)).Single();
        await pair.Server.WaitAssertion(() =>
            Assert.That(bench.EntMan.GetComponent<LabelComponent>(box).CurrentLabel, Is.EqualTo("Tools"), "The box came out without its name."));

        await bench.Send(new SafetyDepositRenameMessage(boxId, "Elsewhere"));
        Assert.That(await Name(), Is.EqualTo("Tools"), "A box that is out was renamed at the console.");

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>Brackets and backslashes in a name are the same after the box has been out and back twice.</summary>
    [Test]
    public async Task NameIsTheSameAfterComingOutAndGoingBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var boxId = await bench.DepositBox();
        const string name = @"[Tools] a\b";

        await bench.Send(new SafetyDepositRenameMessage(boxId, name));

        for (var trip = 0; trip < 2; trip++)
        {
            await bench.Send(new SafetyDepositWithdrawMessage(boxId));
            var box = (await bench.BoxesInWorld(boxId)).Single();
            await pair.Server.WaitAssertion(() =>
                Assert.That(bench.EntMan.GetComponent<LabelComponent>(box).CurrentLabel, Is.EqualTo(FormattedMessage.EscapeText(name))));

            await bench.PutInConsole(box);
            await bench.Send(new SafetyDepositDepositMessage());
            Assert.That((await bench.Db.GetSafetyDepositBox(boxId))!.Nickname, Is.EqualTo(name), $"The name changed on trip {trip + 1}.");
        }

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>Nobody can rename a box that belongs to someone else.</summary>
    [Test]
    public async Task SomeoneElsesBoxKeepsItsName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var boxId = await bench.DepositBox();

        await bench.Send(new SafetyDepositRenameMessage(boxId, "Mine"));
        bench.Character++;
        var other = await bench.Db.PurchaseSafetyDepositBox(bench.UserId, bench.Character, "Other", BoxProto);

        await bench.Send(new SafetyDepositRenameMessage(other.BoxId, "Taken"));
        Assert.That((await bench.Db.GetSafetyDepositBox(boxId))!.Nickname, Is.EqualTo("Mine"), "Precondition: the player can rename a box of their own.");
        Assert.That((await bench.Db.GetSafetyDepositBox(other.BoxId))!.Nickname, Is.Null, "Another character's box was renamed.");

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await bench.Db.DeleteSafetyDepositBox(other.BoxId);
        await pair.CleanReturnAsync();
    }
}
