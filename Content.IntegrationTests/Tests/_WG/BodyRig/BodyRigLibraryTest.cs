using System.Linq;
using Content.Server._WG.BodyRig;
using System.Collections.Generic;
using Content.Server.Database;
using Content.Shared._WG.BodyRig;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>What a player's library takes, and what is kept of what they saved over.</summary>
[TestFixture]
[TestOf(typeof(BodyRigSystem))]
public sealed class BodyRigLibraryTest
{
    private static readonly byte[] Data = { 1 };

    private static string NewHash()
    {
        return Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    }

    [Test]
    public async Task SavingOverIsFree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = Guid.NewGuid();

        var first = NewHash();
        var made = await db.SaveBodyRigAsync(user, 0, "One", first, Data, 8, 1);
        Assert.That(made.Error, Is.Null);

        // A day's one new body is spent, but that one can be worked on for as long as it takes.
        Assert.That((await db.SaveBodyRigAsync(user, 0, "Two", NewHash(), Data, 8, 1)).Error, Is.EqualTo("wg-body-rig-error-daily"));
        var worn = NewHash();
        var second = NewHash();
        for (var i = 0; i < 20; i++)
        {
            var hash = i == 0 ? worn : i == 1 ? second : NewHash();
            var saved = await db.SaveBodyRigAsync(user, made.Entry!.Id, "One", hash, Data, 8, 1, worn: new[] { worn });
            Assert.That(saved.Error, Is.Null);
            Assert.That(saved.Entry!.BodyHash, Is.EqualTo(hash));
        }

        // What was saved over goes, but for the last few and what somebody has on.
        Assert.That(await db.GetBodyRigDataAsync(second), Is.Null, "An early version is still stored.");
        Assert.That(await db.GetBodyRigDataAsync(first), Is.Not.Null, "What counts towards the daily limit was deleted.");
        Assert.That(await db.GetBodyRigDataAsync(worn), Is.Not.Null, "A body worn in the round was deleted.");
        var entry = (await db.GetBodyRigsAsync(user)).Single();
        Assert.That(await db.GetBodyRigDataAsync(entry.BodyHash), Is.Not.Null);

        // Parts have a limit of their own, and neither becomes the other.
        Assert.That((await db.SaveBodyRigAsync(user, 0, "Part", NewHash(), Data, 1, part: true)).Error, Is.Null);
        Assert.That((await db.SaveBodyRigAsync(user, 0, "Part", NewHash(), Data, 1, part: true)).Error, Is.EqualTo("wg-body-rig-error-full-parts"));
        Assert.That((await db.SaveBodyRigAsync(user, entry.Id, "Part", NewHash(), Data, 8, part: true)).Error, Is.EqualTo("wg-body-rig-error-missing"));
        Assert.That((await db.SaveBodyRigAsync(user, 0, "Three", NewHash(), Data, 2)).Error, Is.Null);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SharedIsListedNewestFirst()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = Guid.NewGuid();
        var name = $"Shared {Guid.NewGuid().ToString("N")[..8]}";
        var hashes = new[] { NewHash(), NewHash(), NewHash() };
        var ids = new int[hashes.Length];
        for (var i = 0; i < hashes.Length; i++)
        {
            ids[i] = (await db.SaveBodyRigAsync(user, 0, name, hashes[i], Data, 8)).Entry!.Id;
            Assert.That((await db.SetBodyRigPublishedAsync(user, ids[i], true)).Hash, Is.EqualTo(hashes[i]));
        }

        async Task<string[]> Listed(int skip = 0, bool part = false)
        {
            return (await db.GetSharedBodyRigsAsync(part, name.ToUpperInvariant(), skip, 2)).Select(row => row.Hash).ToArray();
        }

        Assert.That(await Listed(), Is.EqualTo(new[] { hashes[2], hashes[1] }));
        Assert.That(await Listed(2), Is.EqualTo(new[] { hashes[0] }));
        Assert.That(await Listed(0, true), Is.Empty);

        Assert.That((await db.SetBodyRigPublishedAsync(Guid.NewGuid(), ids[0], false)).Hash, Is.Null, "Only its owner stops sharing it.");
        await db.SetBodyRigPublishedAsync(user, ids[2], false);
        await db.SetBodyRigBlockedAsync(hashes[1], true);
        Assert.That(await Listed(), Is.EqualTo(new[] { hashes[0] }));
        Assert.That((await db.SetBodyRigPublishedAsync(user, ids[1], true)).Error, Is.EqualTo("wg-body-rig-error-blocked"), "A blocked body isn't shared.");

        // Their art isn't a body, so no later test on this server may find it shared.
        await db.DeleteBodyRigAsync(user, ids[0]);
        await pair.CleanReturnAsync();
    }

    /// <summary>A body can be kept to one character, and a part is every character's.</summary>
    [Test]
    public async Task OnlyBodiesAreKeptToACharacter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        await db.UpdatePlayerRecordAsync(user, $"Slot{user.UserId.ToString("N")[..8]}", System.Net.IPAddress.Loopback, null);
        await db.InitPrefsAsync(user, Content.Shared.Preferences.HumanoidCharacterProfile.DefaultWithSpecies("Human"), default);
        var part = (await db.SaveBodyRigAsync(user, 0, "Part", NewHash(), Data, 8, part: true)).Entry!.Id;
        var body = (await db.SaveBodyRigAsync(user, 0, "Body", NewHash(), Data, 8)).Entry!.Id;

        Assert.That(await db.SetBodyRigSlotAsync(user, part, 0), Is.False);
        Assert.That(await db.SetBodyRigSlotAsync(user, body, 0), Is.True);
        var rows = await db.GetBodyRigsAsync(user);
        Assert.That(rows.Single(row => row.Id == part).Slot, Is.Null);
        Assert.That(rows.Single(row => row.Id == body).Slot, Is.Zero);
        await pair.CleanReturnAsync();
    }

    /// <summary>A body that is blocked, or saved over with one taken out of the library, stops being shared for good.</summary>
    [Test]
    public async Task WhatIsTakenOutIsNotSharedAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = Guid.NewGuid();
        var keeper = Guid.NewGuid();
        var hash = NewHash();
        var unlisted = NewHash();

        async Task<bool> Shared(Guid of, int id) => (await db.GetBodyRigsAsync(of)).Single(row => row.Id == id).PublishedAt != null;

        var made = (await db.SaveBodyRigAsync(user, 0, "One", hash, Data, 8)).Entry!.Id;
        var kept = (await db.SaveBodyRigAsync(keeper, 0, "One", hash, Data, 8)).Entry!.Id;
        await db.SetBodyRigPublishedAsync(user, made, true);
        await db.SetBodyRigPublishedAsync(keeper, kept, true);
        var stored = await db.SetBodyRigBlockedAsync(hash, true);
        Assert.That(stored?.Uploader, Is.EqualTo(user));
        Assert.That(stored?.Owners, Is.EquivalentTo(new[] { user, keeper }));
        await db.SetBodyRigBlockedAsync(hash, false);
        Assert.That(await Shared(user, made), Is.False);
        Assert.That(await Shared(keeper, kept), Is.False);

        var other = (await db.SaveBodyRigAsync(keeper, 0, "Two", unlisted, Data, 8)).Entry!.Id;
        await db.SetBodyRigUnlistedAsync(unlisted, true);
        await db.SetBodyRigPublishedAsync(user, made, true);
        Assert.That((await db.SaveBodyRigAsync(user, made, "One", NewHash(), Data, 8)).Error, Is.Null);
        Assert.That(await Shared(user, made), Is.True, "A shared entry stays shared when it is worked on.");
        Assert.That((await db.SaveBodyRigAsync(user, made, "One", unlisted, Data, 8)).Error, Is.Null);
        Assert.That(await Shared(user, made), Is.False, "It is saved over what is shared.");

        await db.SetBodyRigUnlistedAsync(unlisted, false);
        await db.DeleteBodyRigAsync(user, made);
        await db.DeleteBodyRigAsync(keeper, kept);
        await db.DeleteBodyRigAsync(keeper, other);
        await pair.CleanReturnAsync();
    }

    /// <summary>What admins take out of the shared library stays out, whoever has it, until they let it back in.</summary>
    [Test]
    public async Task AdminsTakePartsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var name = $"Bad {Guid.NewGuid().ToString("N")[..8]}";
        var hash = NewHash();
        var other = NewHash();
        var maker = new NetUserId(Guid.NewGuid());
        var keeper = Guid.NewGuid();
        await db.UpdatePlayerRecordAsync(maker, name, System.Net.IPAddress.Loopback, null);

        var made = (await db.SaveBodyRigAsync(maker, 0, name, hash, Data, 8, part: true)).Entry!.Id;
        var second = (await db.SaveBodyRigAsync(maker, 0, name, other, Data, 8, part: true)).Entry!.Id;
        var kept = (await db.SaveBodyRigAsync(keeper, 0, name, hash, Data, 8, part: true)).Entry!.Id;
        foreach (var (user, id) in new[] { (maker.UserId, made), (maker.UserId, second), (keeper, kept) })
        {
            Assert.That((await db.SetBodyRigPublishedAsync(user, id, true)).Error, Is.Null);
        }

        async Task<List<BodyRigAdminRow>> Rows(BodyRigAdminFilter filter, bool part = true, string search = null)
        {
            return await db.GetBodyRigAdminRowsAsync(filter, part, search ?? name.ToUpperInvariant(), 0, 10);
        }

        var rows = await Rows(BodyRigAdminFilter.Shared);
        Assert.That(rows.Select(r => r.Hash), Is.EqualTo(new[] { hash, other, hash }), "Newest first, every copy.");
        Assert.That(rows[2].OwnerName, Is.EqualTo(name));
        Assert.That(rows[2].Kept, Is.EqualTo(2));
        Assert.That(await Rows(BodyRigAdminFilter.Shared, false), Is.Empty);
        Assert.That(await Rows(BodyRigAdminFilter.Saved, search: hash[..20]), Has.Count.EqualTo(2), "Found by hash.");

        // Taken out, no copy of it is shared, and none can be.
        Assert.That(await db.SetBodyRigUnlistedAsync(NewHash(), true), Is.Null);
        Assert.That(await db.SetBodyRigUnlistedAsync(hash, true), Is.EquivalentTo(new[] { maker.UserId, keeper }));
        Assert.That((await Rows(BodyRigAdminFilter.Shared)).Select(r => r.Hash), Is.EqualTo(new[] { other }));
        Assert.That((await Rows(BodyRigAdminFilter.Unlisted)).Select(r => r.Hash), Is.EqualTo(new[] { hash }));
        Assert.That((await db.GetSharedBodyRigsAsync(true, name, 0, 10)).Select(r => r.Hash), Is.EqualTo(new[] { other }));
        Assert.That((await db.SetBodyRigPublishedAsync(keeper, kept, true)).Error, Is.EqualTo("wg-body-rig-error-unlisted"));
        Assert.That(await db.GetBodyRigDataAsync(hash), Is.Not.Null, "Those who have it keep it.");

        // Deleting it from every library doesn't let it back in.
        await db.DeleteBodyRigAsync(keeper, kept);
        await db.DeleteBodyRigAsync(maker, made);
        for (var i = 0; i < 20; i++)
        {
            await db.SaveBodyRigAsync(maker, second, name, i == 19 ? other : NewHash(), Data, 8, part: true);
        }

        await db.PurgeUnusedBodyRigsAsync(TimeSpan.Zero);
        await db.PurgeUnusedBodyRigsAsync(TimeSpan.Zero);
        rows = await Rows(BodyRigAdminFilter.Unlisted, search: hash);
        Assert.That(rows, Has.Count.EqualTo(1));
        Assert.That(rows[0].Name, Is.Empty);
        made = (await db.SaveBodyRigAsync(maker, 0, name, hash, Data, 8, part: true)).Entry!.Id;
        Assert.That((await db.SetBodyRigPublishedAsync(maker, made, true)).Error, Is.EqualTo("wg-body-rig-error-unlisted"));
        await db.SetBodyRigUnlistedAsync(hash, false);
        Assert.That((await db.SetBodyRigPublishedAsync(maker, made, true)).Error, Is.Null);

        // Blocked ones can still be looked at, and nobody else gets them.
        await db.SetBodyRigBlockedAsync(hash, true);
        Assert.That((await Rows(BodyRigAdminFilter.Blocked)).Select(r => r.Hash), Is.EqualTo(new[] { hash }));
        Assert.That(await db.GetAnyBodyRigDataAsync(hash), Is.EqualTo(Data));
        Assert.That(await db.GetBodyRigDataAsync(hash), Is.Null);

        // A player stopped from sharing shares nothing, until they are let to again.
        Assert.That(await db.SetBodyRigSharingBanAsync(Guid.NewGuid(), true, "admin"), Is.False, "No such player.");
        Assert.That(await db.SetBodyRigSharingBanAsync(maker, true, "admin"), Is.True);
        Assert.That(await db.SetBodyRigSharingBanAsync(maker, true, "admin"), Is.True);
        Assert.That(await Rows(BodyRigAdminFilter.Shared), Is.Empty);
        Assert.That((await Rows(BodyRigAdminFilter.Saved)).Select(r => r.Banned), Is.Not.Empty.And.All.True);
        Assert.That((await db.SetBodyRigPublishedAsync(maker, second, true)).Error, Is.EqualTo("wg-body-rig-error-banned"));
        Assert.That(await db.SetBodyRigSharingBanAsync(maker, false, "admin"), Is.True);
        Assert.That((await db.SetBodyRigPublishedAsync(maker, second, true)).Error, Is.Null);

        // Their art isn't a body, so no later test on this server may find it shared.
        await db.DeleteBodyRigAsync(maker, second);
        await db.DeleteBodyRigAsync(maker, made);
        await pair.CleanReturnAsync();
    }
}
