#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Guidebook.Account;
using Content.Client._WG.Guidebook.UI;
using Content.Client._WG.LoreBook;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Guidebook.Account;
using Content.Server.Database;
using Content.Shared._WG.Guidebook.Account;
using Content.Shared.Guidebook;
using Robust.Server.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>
/// The per-account guidebook document: its limits and cleanup, favourite changes, the New and Updated decision, and the
/// server applying a client's changes and saving them.
/// </summary>
[TestFixture]
[TestOf(typeof(WGGuidebookAccountSystem))]
public sealed class WGGuidebookAccountTest
{
    private const string HashA = "0123456789abcdef";
    private const string HashB = "fedcba9876543210";

    private static readonly HashSet<string> Known = new() { "A", "B", "C", "D" };

    private static bool IsKnown(string id)
    {
        return Known.Contains(id);
    }

    [Test]
    public void ParsesFormatsAndDropsUnknownFields()
    {
        var data = new WGGuideAccountData { Seeded = true, LicenseAgreed = true, LicenseAgreedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) };
        data.Favorites.Add("A");
        data.Read["B"] = HashA;

        var json = WGGuideAccountSerializer.Serialize(data);
        Assert.That(json, Does.Contain("\"favorites\":[\"A\"]").And.Contain("\"read\":{\"B\":\"" + HashA + "\"}")
            .And.Contain("\"licenseAgreed\":true"));

        var back = WGGuideAccountSerializer.Deserialize(json);
        Assert.That(back, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(back!.Favorites, Is.EqualTo(new[] { "A" }));
            Assert.That(back.Read, Is.EquivalentTo(new Dictionary<string, string> { ["B"] = HashA }));
            Assert.That(back.Seeded);
            Assert.That(back.LicenseAgreed);
            Assert.That(back.LicenseAgreedAt, Is.EqualTo(data.LicenseAgreedAt));
        });

        var newer = WGGuideAccountSerializer.Deserialize("{\"version\":9,\"favorites\":[\"A\"],\"future\":{\"x\":1}}");
        Assert.That(newer?.Favorites, Is.EqualTo(new[] { "A" }), "Fields from a newer version are skipped.");
        Assert.That(WGGuideAccountSerializer.Deserialize("not json"), Is.Null);
    }

    [Test]
    public void SanitizeDropsUnknownIdsBadHashesAndExcess()
    {
        var data = new WGGuideAccountData { Version = 0 };
        data.Favorites.AddRange(new[] { "A", "Gone", "A", "B" });
        data.Read["A"] = "ABCDEF0123456789";
        data.Read["B"] = "short";
        data.Read["C"] = "0123456789abcdeg";
        data.Read["Gone"] = HashA;
        data.Sanitize(IsKnown);

        Assert.Multiple(() =>
        {
            Assert.That(data.Version, Is.EqualTo(WGGuideAccountData.CurrentVersion));
            Assert.That(data.Favorites, Is.EqualTo(new[] { "A", "B" }));
            Assert.That(data.Read, Is.EquivalentTo(new Dictionary<string, string> { ["A"] = "abcdef0123456789" }));
        });

        var big = new WGGuideAccountData();
        for (var i = 0; i < WGGuideAccountData.MaxFavorites + 20; i++)
        {
            big.Favorites.Add($"P{i}");
            big.Read[$"P{i}"] = HashA;
        }

        for (var i = 0; i < WGGuideAccountData.MaxRead + 20; i++)
        {
            big.Read[$"R{i}"] = HashA;
        }

        big.Sanitize(_ => true);
        Assert.Multiple(() =>
        {
            Assert.That(big.Favorites, Has.Count.EqualTo(WGGuideAccountData.MaxFavorites));
            Assert.That(big.Read, Has.Count.EqualTo(WGGuideAccountData.MaxRead));
            Assert.That(big.AddFavorite("Extra", _ => true), Is.False, "A full list takes no more.");
            Assert.That(big.MarkRead("Extra", HashA, _ => true), Is.False, "A full read list takes no new page.");
            Assert.That(big.MarkRead("R0", HashB, _ => true), "A page already listed can still change.");
        });
    }

    [Test]
    public void FavoritesAddRemoveAndReorder()
    {
        var data = new WGGuideAccountData();
        Assert.Multiple(() =>
        {
            Assert.That(data.AddFavorite("A", IsKnown));
            Assert.That(data.AddFavorite("B", IsKnown));
            Assert.That(data.AddFavorite("C", IsKnown));
            Assert.That(data.AddFavorite("A", IsKnown), Is.False, "No repeats.");
            Assert.That(data.AddFavorite("Gone", IsKnown), Is.False, "Only guide entries.");
        });

        Assert.That(data.MoveFavorite("C", 0));
        Assert.That(data.Favorites, Is.EqualTo(new[] { "C", "A", "B" }));
        Assert.That(data.MoveFavorite("C", 99));
        Assert.That(data.Favorites, Is.EqualTo(new[] { "A", "B", "C" }), "The index is clamped.");
        Assert.That(data.MoveFavorite("Gone", 0), Is.False);

        Assert.That(data.ReorderFavorites(new[] { "C", "Gone", "C", "A" }));
        Assert.That(data.Favorites, Is.EqualTo(new[] { "C", "A", "B" }), "Unknown and repeated IDs are skipped; the rest keep their order.");
        Assert.That(data.ReorderFavorites(new[] { "C", "A", "B" }), Is.False);

        Assert.That(data.RemoveFavorite("A"));
        Assert.That(data.RemoveFavorite("A"), Is.False);
        Assert.That(data.Favorites, Is.EqualTo(new[] { "C", "B" }));
    }

    [Test]
    public void NewAndUpdatedMarks()
    {
        var data = new WGGuideAccountData();
        Assert.That(data.MarkRead("A", HashA, IsKnown));
        Assert.Multiple(() =>
        {
            Assert.That(data.MarkRead("A", HashA, IsKnown), Is.False, "Same hash again changes nothing.");
            Assert.That(data.MarkRead("A", "nothex", IsKnown), Is.False);
            Assert.That(data.MarkRead("Gone", HashA, IsKnown), Is.False);

            Assert.That(data.MarkFor("A", HashA), Is.EqualTo(WGGuideMark.None));
            Assert.That(data.MarkFor("A", HashB), Is.EqualTo(WGGuideMark.Updated));
            Assert.That(data.MarkFor("B", HashA), Is.EqualTo(WGGuideMark.New));
            Assert.That(WGGuideAccountData.MarkOf(HashA.ToUpperInvariant(), HashA), Is.EqualTo(WGGuideMark.None));
            Assert.That(WGGuideAccountData.IsHash(HashA));
            Assert.That(WGGuideAccountData.IsHash(null), Is.False);
            Assert.That(WGGuideAccountData.IsHash(HashA + "0"), Is.False);
        });
    }

    /// <summary>Contents rows get a favourite star for guide entries that aren't lore, drawn in both Font Awesome styles.</summary>
    [Test]
    public async Task StarredRowsAreBookPages()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var account = client.System<WGGuideAccountClientSystem>();
            var lore = client.System<WGLoreBookSystem>();
            var entries = client.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<GuideEntryPrototype>().ToList();
            var page = entries.First(e => !lore.IsLore(e.ID));
            var lorePage = entries.FirstOrDefault(e => lore.IsLore(e.ID));

            Assert.Multiple(() =>
            {
                Assert.That(account.IsBookEntry(page.ID), $"{page.ID} should get a star.");
                Assert.That(account.IsBookEntry("WGNoSuchGuideEntry"), Is.False, "An entry that isn't a prototype has no page to keep.");
                if (lorePage != null)
                    Assert.That(account.IsBookEntry(lorePage.ID), Is.False, "Lore opens in the Lore Book, not the guidebook.");

                Assert.That(WGFontAwesome.HasStyle(WGGuideTreeStars.Icon, WGFontAwesomeStyle.Solid));
                Assert.That(WGFontAwesome.HasStyle(WGGuideTreeStars.Icon, WGFontAwesomeStyle.Regular));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ServerAppliesChangesAndSaves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var players = server.ResolveDependency<IPlayerManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var account = server.System<WGGuidebookAccountSystem>();
        var clientAccount = client.System<WGGuideAccountClientSystem>();

        var session = players.Sessions.Single();
        var user = session.UserId;
        var ids = prototypes.EnumeratePrototypes<GuideEntryPrototype>().Select(p => p.ID).OrderBy(id => id, StringComparer.Ordinal).Take(2).ToArray();
        var favorite = ids[0];
        var read = ids[1];

        await WaitFor(pair, () => account.IsLoaded(session), "The server never loaded the document.");
        await pair.RunTicksSync(5);
        Assert.That(clientAccount.HasState, "The client never got its document.");

        await client.WaitPost(() =>
        {
            if (clientAccount.IsFavorite(favorite))
                clientAccount.ToggleFavorite(favorite);
        });
        await WaitFor(pair, () => account.Get(session)?.IsFavorite(favorite) == false, "The favourite was never cleared.");

        await client.WaitPost(() =>
        {
            Assert.That(clientAccount.ToggleFavorite(favorite));
            clientAccount.MarkRead(read, HashA);
            clientAccount.FlushReads();
        });
        await WaitFor(pair, () => account.Get(session) is { } data && data.IsFavorite(favorite) && data.Read.GetValueOrDefault(read) == HashA,
            "The server never applied the changes.");

        // A page the client says it read must exist and carry a real hash.
        await client.WaitPost(() => client.EntMan.EntityNetManager.SendSystemNetworkMessage(new WGGuideReadEvent
        {
            Pages = new Dictionary<string, string> { ["WGNoSuchGuideEntry"] = HashA, [favorite] = "bad" },
        }));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var data = account.Get(session)!;
            Assert.That(data.Read.ContainsKey("WGNoSuchGuideEntry"), Is.False);
            Assert.That(data.Read.GetValueOrDefault(favorite), Is.Not.EqualTo("bad"));
        });

        await Await(pair, () => account.FlushAsync(user));
        var saved = await Await(pair, () => db.GetGuidebookPlayerDataAsync(user.UserId));
        Assert.That(saved, Is.Not.Null, "The document was never written.");
        var parsed = WGGuideAccountSerializer.Deserialize(saved!);
        Assert.Multiple(() =>
        {
            Assert.That(parsed?.Favorites, Does.Contain(favorite));
            Assert.That(parsed?.Read.GetValueOrDefault(read), Is.EqualTo(HashA));
        });

        await server.WaitPost(() => account.SetLicenseAgreed(session));
        await server.WaitAssertion(() => Assert.That(account.LicenseAgreed(session)));
        string? licensed = null;
        for (var i = 0; i < 20 && licensed?.Contains("\"licenseAgreed\":true") != true; i++)
        {
            await pair.RunTicksSync(5);
            licensed = await Await(pair, () => db.GetGuidebookPlayerDataAsync(user.UserId));
        }

        Assert.That(licensed, Does.Contain("\"licenseAgreed\":true").And.Contain("licenseAgreedAt"));

        // The server takes WGGuidebookAccountSystem.UpdatesPerSecond changes a second of real time and this test has sent that many.
        await Task.Delay(TimeSpan.FromSeconds(1.1));
        await client.WaitPost(() => clientAccount.ToggleFavorite(favorite));
        await WaitFor(pair, () => account.Get(session)?.IsFavorite(favorite) == false, "The favourite was never removed.");
        await Await(pair, () => account.FlushAsync(user));

        await pair.CleanReturnAsync();
    }

    private static async Task WaitFor(TestPair pair, Func<bool> done, string message)
    {
        var met = false;
        for (var i = 0; i < 300 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await pair.Server.WaitPost(() => met = done());
        }

        Assert.That(met, message);
    }

    private static async Task<T> Await<T>(TestPair pair, Func<Task<T>> start)
    {
        Task<T> task = default!;
        await pair.Server.WaitPost(() => task = start());
        for (var i = 0; i < 600 && !task.IsCompleted; i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(task.IsCompleted, "The database call never finished.");
        return await task;
    }
}
