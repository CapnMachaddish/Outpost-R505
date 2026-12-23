#nullable enable
using System.Linq;
using Content.Server._WG.PowderToy;
using Content.Shared._WG.PowderToy;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.PowderToy;

/// <summary>Sharing, finding, liking and removing creations in The Powder Toy's gallery.</summary>
[TestFixture]
[TestOf(typeof(PowderGallerySystem))]
public sealed class PowderGalleryTest
{
    private static readonly byte[] Thumbnail =
        PowderGalleryRules.PackThumbnail(new byte[PowderGalleryRules.ThumbnailWidth * PowderGalleryRules.ThumbnailHeight * 3]);

    [Test]
    public async Task ShareFindLikeAndRemove()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var gallery = server.System<PowderGallerySystem>();
        await PoolManager.WaitUntil(server, () => gallery.Loaded);

        // Names of this run's own, since pooled servers keep their database.
        var run = Guid.NewGuid().ToString("N")[..12];
        var author = new NetUserId(Guid.NewGuid());
        var fan = new NetUserId(Guid.NewGuid());
        var other = new NetUserId(Guid.NewGuid());

        await Run(async () =>
        {
            Assert.That(await Share(author, $"  Volcano \n {run} ", "Lava and water"), Is.EqualTo(PowderShareResult.Shared));
            Assert.That(await Share(author, $"Castle {run}", "A siege"), Is.EqualTo(PowderShareResult.Shared));
            Assert.That(await Share(author, "   ", ""), Is.EqualTo(PowderShareResult.NoTitle));
            Assert.That(await Share(author, "\u200b\u202e", ""), Is.EqualTo(PowderShareResult.NoTitle), "An invisible name is no name.");
            Assert.That(await gallery.Share(author, "Author", "Bad", "", 1, new byte[64], Thumbnail), Is.EqualTo(PowderShareResult.Invalid));
            Assert.That(await gallery.Share(author, "Author", "Bad", "", 1, NewSave(), new byte[10]), Is.EqualTo(PowderShareResult.Invalid));

            var newest = await Find(fan, PowderGallerySort.Newest, run);
            Assert.That(newest.Entries.Select(e => e.Title), Is.EqualTo(new[] { $"Castle {run}", $"Volcano {run}" }));
            var volcano = newest.Entries[1];
            var castle = newest.Entries[0];

            // Words can be in any field and any order.
            Assert.That((await Find(fan, PowderGallerySort.Top, $"LAVA {run}")).Entries.Single().Id, Is.EqualTo(volcano.Id));
            Assert.That((await Find(fan, PowderGallerySort.Top, $"lava siege {run}")).Entries, Is.Empty);

            // One +1 each, never on your own, and it can be taken back.
            Assert.That((await gallery.SetLiked(fan, volcano.Id, true))?.Likes, Is.EqualTo(1));
            Assert.That((await gallery.SetLiked(fan, volcano.Id, true))?.Likes, Is.EqualTo(1));
            Assert.That((await gallery.SetLiked(other, volcano.Id, true))?.Likes, Is.EqualTo(2));
            Assert.That(await gallery.SetLiked(author, volcano.Id, true), Is.Null);
            var top = await Find(fan, PowderGallerySort.Top, run);
            Assert.That(top.Entries.Select(e => (e.Id, e.Likes, e.Liked)), Is.EqualTo(new[] { (volcano.Id, 2, true), (castle.Id, 0, false) }));
            Assert.That((await gallery.SetLiked(fan, volcano.Id, false))?.Likes, Is.EqualTo(1));
            Assert.That((await gallery.SetLiked(fan, volcano.Id, false))?.Likes, Is.EqualTo(1));

            // Only the author can delete, and a moderator's removal hides it from everyone until it is undone.
            Assert.That(await gallery.Delete(fan, castle.Id), Is.False);
            Assert.That(await gallery.GetSave(castle.Id), Is.Not.Null);
            Assert.That(await gallery.SetRemoved(castle.Id, true, "Test"), Is.True);
            Assert.That(await gallery.GetSave(castle.Id), Is.Null);
            Assert.That((await Find(author, PowderGallerySort.Yours, run)).Entries.Single().Id, Is.EqualTo(volcano.Id));
            Assert.That(await gallery.SetRemoved(castle.Id, false, "Test"), Is.True);
            Assert.That((await Find(author, PowderGallerySort.Yours, run)).Total, Is.EqualTo(2));
            Assert.That(await gallery.Delete(author, castle.Id), Is.True);
            Assert.That(await gallery.Delete(author, volcano.Id), Is.True);
            Assert.That((await Find(fan, PowderGallerySort.Top, run)).Total, Is.Zero);

            // Deleting doesn't make room for more in a day. Two were shared and deleted above.
            server.CfgMan.SetCVar(PowderGalleryCVars.DailyShares, 3);
            Assert.That(await Share(author, $"Third {run}", ""), Is.EqualTo(PowderShareResult.Shared));
            Assert.That(await Share(author, $"Fourth {run}", ""), Is.EqualTo(PowderShareResult.DailyLimit));
            server.CfgMan.SetCVar(PowderGalleryCVars.DailyShares, PowderGalleryCVars.DailyShares.DefaultValue);
        });

        await pair.CleanReturnAsync();
        return;

        // Server tasks carry on on the server's thread, so they only finish while ticks run.
        async Task Run(Func<Task> start)
        {
            Task? task = null;
            await server.WaitPost(() => task = start());
            for (var i = 0; i < 600 && !task!.IsCompleted; i++)
            {
                await pair.RunTicksSync(1);
                await Task.Delay(5);
            }

            Assert.That(task!.IsCompleted, Is.True, "The gallery took too long.");
            await task;
        }

        Task<PowderShareResult> Share(NetUserId user, string title, string description)
        {
            return gallery.Share(user, "Author", title, description, 100, NewSave(), Thumbnail);
        }

        Task<PowderGalleryPageEvent> Find(NetUserId user, PowderGallerySort sort, string search)
        {
            return gallery.GetPage(user, 1, sort, search, 0);
        }
    }

    /// <summary>Something the server takes for a save, different each time.</summary>
    private static byte[] NewSave()
    {
        return PowderGalleryRules.SaveHeader.Concat(Guid.NewGuid().ToByteArray()).ToArray();
    }
}
