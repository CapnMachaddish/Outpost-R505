#nullable enable
using System.Linq;
using Content.Server._WG.CodaSites;
using Content.Shared._WG.CodaSites;
using Content.Shared._WG.CodaSong;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.CodaSites;

/// <summary>
/// Every site has pieces to sing whose stems exist, a placed site has a singer heard past its hull, and its singers
/// turn and settle.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCodaSiteSystem))]
public sealed class CodaSiteSongTest
{
    private static readonly string[] Parts = { "soprano", "alto", "tenor", "bass", "profondo" };

    [Test]
    public async Task EverySiteHasAPieceToSing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var protos = server.ResolveDependency<IPrototypeManager>();
            var res = server.ResolveDependency<IResourceManager>();
            var songs = protos.EnumeratePrototypes<WGCodaSongPrototype>().ToList();
            Assert.Multiple(() =>
            {
                foreach (var site in protos.EnumeratePrototypes<WGCodaSitePrototype>())
                {
                    Assert.That(site.Song, Is.Not.Null, $"{site.ID} sings nothing.");
                    var pieces = songs.Where(s => s.Source == site.Song).ToList();
                    Assert.That(pieces, Is.Not.Empty, $"{site.ID} sings '{site.Song}', which no piece is written for.");
                    foreach (var piece in pieces)
                    {
                        Assert.That(piece.Seconds, Is.GreaterThan(0f), $"{piece.ID} has no length.");
                        foreach (var part in Parts)
                        {
                            Assert.That(piece.Stems.TryGetValue(part, out var clean) && res.ContentFileExists(clean), Is.True,
                                $"{piece.ID} has no {part} stem.");
                            Assert.That(piece.Turned.TryGetValue(part, out var turned) && res.ContentFileExists(turned), Is.True,
                                $"{piece.ID} has no turned {part} stem, so the site can't go wrong.");
                        }
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Last Anchor's singers are clean while it holds, turn while it fails and settle once it catches.</summary>
    [Test]
    public async Task LastAnchorTurnsItsSingersWhileItFails()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var sites = em.System<WGCodaSiteSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid grid = default, singer = default, core = default;

        await server.WaitAssertion(() =>
        {
            em.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
            var site = server.ResolveDependency<IPrototypeManager>().Index<WGCodaSitePrototype>("WGCodaSiteLastAnchor");
            Assert.That(sites.TryPlace(map.MapUid, site, out grid), Is.True);
            Assert.That(sites.SingerOn(grid), Is.Not.Null, "The Last Anchor was placed without a singer.");
            singer = sites.SingerOn(grid)!.Value;
            var source = em.GetComponent<WGSongSourceComponent>(singer);
            Assert.That(source.Source, Is.EqualTo(site.Song));
            Assert.That(source.Turned, Is.EqualTo(0f), "A site that shelters should sing clean.");
            var box = em.GetComponent<MapGridComponent>(grid).LocalAABB;
            Assert.That(source.Range, Is.GreaterThan(box.Size.Length() / 2f), "The song should carry past the hull.");
            Assert.That(em.GetComponent<TransformComponent>(singer).ParentUid, Is.EqualTo(grid));
            core = em.EntityQuery<WGLastAnchorComponent, TransformComponent>().First(e => e.Item2.GridUid == grid).Item2.Owner;
        });
        await pair.RunSeconds(2.5f);

        // It fails now, and stays failed.
        await server.WaitPost(() =>
        {
            var anchor = em.GetComponent<WGLastAnchorComponent>(core);
            anchor.FailTime = TimeSpan.FromMinutes(5);
            anchor.NextSwitch = timing.CurTime;
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGLastAnchorComponent>(core).Holding, Is.False);
            Assert.That(em.GetComponent<WGSongSourceComponent>(singer).Turned, Is.EqualTo(1f).Within(0.001f),
                "The singers should have turned while the anchor fails.");
            // It catches.
            em.GetComponent<WGLastAnchorComponent>(core).NextSwitch = timing.CurTime;
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGLastAnchorComponent>(core).Holding, Is.True);
            Assert.That(em.GetComponent<WGSongSourceComponent>(singer).Turned, Is.InRange(0.5f, 0.99f),
                "The singers should be settling, slowly, once the anchor holds.");
        });
        await pair.RunSeconds(25f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGSongSourceComponent>(singer).Turned, Is.EqualTo(0f).Within(0.001f),
                "The singers should have come all the way back.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A site to fear sings partly turned, a passing wrong turns it further, and it comes back to where it stood.</summary>
    [Test]
    public async Task ATurnEndsOnItsOwn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var sites = em.System<WGCodaSiteSystem>();
        EntityUid grid = default, singer = default;
        var rest = 0f;

        await server.WaitAssertion(() =>
        {
            em.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
            var site = server.ResolveDependency<IPrototypeManager>().Index<WGCodaSitePrototype>("WGCodaSiteGraveyard");
            rest = site.SongTurned;
            Assert.That(rest, Is.GreaterThan(0f), "A site to fear should sing wrong from the start.");
            Assert.That(sites.TryPlace(map.MapUid, site, out grid), Is.True);
            singer = sites.SingerOn(grid)!.Value;
            Assert.That(em.GetComponent<WGSongSourceComponent>(singer).Turned, Is.EqualTo(rest));
            sites.TurnSong(grid, 1f, TimeSpan.FromSeconds(3));
            // A lesser, shorter wrong doesn't loosen the hold.
            sites.TurnSong(grid, 0.6f, TimeSpan.FromSeconds(1));
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGSongSourceComponent>(singer).Turned, Is.GreaterThan(0.9f),
                "The singers should have turned.");
        });
        await pair.RunSeconds(20f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGSongSourceComponent>(singer).Turned, Is.EqualTo(rest).Within(0.001f),
                "The singers should have come back to where they stood.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The keeper's word on still water gives the nearest Rest's bearing and distance from where he stands.</summary>
    [Test]
    public async Task StillWaterIsToldByBearingAndDistance()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sites = em.System<WGCodaSiteSystem>();
            var rests = em.System<Content.Server._WG.Rests.WGRestSystem>();
            em.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
            var at = new System.Numerics.Vector2(90000f, 10000f);
            var asked = em.SpawnEntity(null, new Robust.Shared.Map.MapCoordinates(at, map.MapId));
            foreach (var (uid, _, _) in rests.RestsOn(map.MapUid))
            {
                em.DeleteEntity(uid);
            }

            Assert.That(sites.StillWater(asked), Is.Null, "With no Rest on the map there is nothing to point at.");

            // Due east, twelve kilometres; a farther one to the north is not the one named.
            rests.PlaceAt(map.MapUid, at + new System.Numerics.Vector2(12000f, 0f));
            rests.PlaceAt(map.MapUid, at + new System.Numerics.Vector2(0f, 30000f));
            Assert.That(sites.StillWater(asked), Is.EqualTo((90, 12)));

            var loc = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>();
            var prefix = $"wg-codasite-keeper-says-{WGCodaSiteSystem.StillWaterTopic}";
            Assert.That(loc.HasString($"{prefix}-keys") && loc.HasString($"{prefix}-none-1"), Is.True);
            Assert.That(loc.GetString($"{prefix}-1", ("name", "x"), ("bearing", 90), ("km", 12)), Does.Contain("90").And.Contain("12"),
                "The keeper's first word on still water should say where it is.");
        });

        await pair.CleanReturnAsync();
    }
}
