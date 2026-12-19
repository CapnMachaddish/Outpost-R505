#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Remade.Dread;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Remade.Corruption;
using Content.Server._WG.Remade.Director;
using Content.Server._WG.Remade.Dread;
using Content.Server._WG.Remade.Gifts;
using Content.Server._WG.Remade.Monolith;
using Content.Server.Power.Components;
using Content.Shared._WG.Remade;
using Content.Shared._WG.Remade.Dread;
using Content.Shared.CCVar;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Remade;

/// <summary>Remembers each time the biohazard alarm starts to play.</summary>
public sealed partial class WGDreadAlarmObserver : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    public readonly Dictionary<EntityUid, TimeSpan> Plays = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out var uid, out var audio))
        {
            if (audio.FileName == DreadTest.AlarmPath && !Plays.ContainsKey(uid))
                Plays[uid] = _timing.CurTime;
        }
    }
}

/// <summary>The three-play alarm, and the whispers, glimpses and warped screen the stone puts in every head.</summary>
[TestFixture]
public sealed class DreadTest
{
    public const string AlarmPath = "/Audio/_WG/Remade/monolith/alarm.ogg";

    private static EntityCoordinates At(TestMapData map, float x, float y) => WGRemadeDirectorTest.At(map, x, y);

    /// <summary>A Scion with its Director removed, so a test sees only the dread.</summary>
    private static Entity<WGMonolithComponent> SpawnScion(IEntityManager entMan, EntityCoordinates at, float resonance)
    {
        var uid = entMan.SpawnAttachedTo("WGMonolithScion", at);
        entMan.GetComponent<WGRemadeDirectorComponent>(uid).BuildUp = false;
        entMan.RemoveComponent<WGRemadeDirectorComponent>(uid);
        var comp = entMan.GetComponent<WGMonolithComponent>(uid);
        comp.Resonance = resonance;
        return (uid, comp);
    }

    private static void AssertThreeSeparatePlays(WGDreadAlarmObserver observer, TimeSpan clip, string what)
    {
        var starts = observer.Plays.Values.OrderBy(time => time).ToList();
        Assert.That(starts, Has.Count.EqualTo(3), $"{what} played the alarm {starts.Count} times, not 3.");
        for (var i = 1; i < starts.Count; i++)
        {
            var gap = (starts[i] - starts[i - 1]).TotalSeconds;
            Assert.That(gap, Is.GreaterThanOrEqualTo(clip.TotalSeconds - 0.05), $"{what}: play {i + 1} began {gap:F2} s after the last, inside its {clip.TotalSeconds:F2} s.");
            Assert.That(gap, Is.LessThan(clip.TotalSeconds + 0.5), $"{what}: play {i + 1} came {gap:F2} s after the last, not back to back.");
        }
    }

    [Test]
    public async Task TheCrescendoAlarmPlaysThreeTimesBackToBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var audio = entMan.System<SharedAudioSystem>();
        var observer = entMan.System<WGDreadAlarmObserver>();
        TimeSpan clip = default;

        await server.WaitPost(() =>
        {
            observer.Plays.Clear();
            clip = audio.GetAudioLength(audio.ResolveSound(new SoundPathSpecifier(AlarmPath)));
            WGRemadeDirectorTest.LayDeck(pair, map);
            var scion = SpawnScion(entMan, At(map, 0, 0), 99.95f);
            entMan.System<WGMonolithSystem>().AddResonance(scion, 1f);
            Assert.That(scion.Comp!.Stage, Is.EqualTo(WGMonolithStage.Crescendo));
        });

        await pair.RunSeconds((float) clip.TotalSeconds * 3f + 3f);

        await server.WaitAssertion(() => AssertThreeSeparatePlays(observer, clip, "the Crescendo"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheLockdownAlarmPlaysThreeTimesBackToBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var audio = entMan.System<SharedAudioSystem>();
        var observer = entMan.System<WGDreadAlarmObserver>();
        EntityUid scion = default, crewman = default;
        TimeSpan clip = default;

        await server.WaitPost(() =>
        {
            observer.Plays.Clear();
            clip = audio.GetAudioLength(audio.ResolveSound(new SoundPathSpecifier(AlarmPath)));
            WGRemadeDirectorTest.LayDeck(pair, map);
            crewman = WGRemadeDirectorTest.SpawnCrewman(pair, At(map, 0, 0));
            scion = SpawnScion(entMan, At(map, -20, 20), 5f);
            var door = entMan.SpawnAttachedTo("Airlock", At(map, 4, 0));
            entMan.GetComponent<ApcPowerReceiverComponent>(door).NeedsPower = false;
        });
        await pair.RunTicksSync(30);

        await server.WaitPost(() =>
        {
            var director = entMan.AddComponent<WGRemadeDirectorComponent>(scion);
            var bolted = entMan.System<WGRemadeDirectorSystem>().Lockdown((scion, director), crewman, 3f);
            Assert.That(bolted, Is.GreaterThan(0), "the lockdown bolted nothing, so it sounded no alarm.");
        });

        await pair.RunSeconds((float) clip.TotalSeconds * 3f + 3f);

        await server.WaitAssertion(() =>
        {
            AssertThreeSeparatePlays(observer, clip, "the lockdown");
            entMan.RemoveComponent<WGRemadeDirectorComponent>(scion);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheAlarmStopsWhenItsEntityIsDeleted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var alarm = entMan.System<WGDreadAlarmSystem>();
        var observer = entMan.System<WGDreadAlarmObserver>();
        EntityUid host = default;

        await server.WaitPost(() =>
        {
            observer.Plays.Clear();
            host = entMan.SpawnAttachedTo(null, map.GridCoords);
            alarm.Start(host, new SoundPathSpecifier(AlarmPath));
        });
        await pair.RunSeconds(1.5f);
        await server.WaitPost(() => entMan.DeleteEntity(host));
        await pair.RunSeconds(10f);

        await server.WaitAssertion(() =>
        {
            Assert.That(observer.Plays, Has.Count.EqualTo(1), "the alarm kept playing for an entity that was gone.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryWhisperAndScrawlHasItsWords()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var loc = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var keys = WGDreadSystem.AllWhisperKeys().Concat(Enumerable.Range(1, 30).Select(n => $"wg-remade-scrawl-{n}")).ToList();
            Assert.That(keys, Has.Count.GreaterThanOrEqualTo(60));
            foreach (var key in keys)
            {
                Assert.That(loc.TryGetString(key, out var text, ("name", "Rook")), Is.True, $"{key} has no words.");
                Assert.That(text, Does.Not.Contain("Marker").IgnoreCase, $"{key} says Marker.");
                Assert.That(text, Does.Not.Contain("Make us whole").IgnoreCase, $"{key} says Make us whole.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Puts the single player on a map of its own, far from or alongside a Scion, and counts what the stone does to them.</summary>
    private static async Task<(int Whispers, int Glimpses, int Pulses)> CountOver(
        TestPair pair, float resonance, bool sameMap, float away, float seconds, bool sector = true)
    {
        return (await CountAndDescribe(pair, resonance, sameMap, away, seconds, sector)).Counts;
    }

    /// <summary>As <see cref="CountOver"/>, with where the player and the stone ended up, for a failure message.</summary>
    private static async Task<((int Whispers, int Glimpses, int Pulses) Counts, string State)> CountAndDescribe(
        TestPair pair, float resonance, bool sameMap, float away, float seconds, bool sector = true)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        TestMapData? other = sameMap ? null : await pair.CreateTestMap();
        var map = await pair.CreateTestMap();
        EntityUid crewman = default, scion = default;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGDreadCVars.Sector, sector);
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entMan, At(map, 0, 0), resonance);
            crewman = WGRemadeDirectorTest.SpawnCrewman(pair, sameMap ? new EntityCoordinates(map.MapUid, new System.Numerics.Vector2(away, 0f)) : new EntityCoordinates(other!.MapUid, System.Numerics.Vector2.Zero));
            // A carp can't shed its heat in the vacuum and cooks to death in about four minutes, which ends the count early.
            entMan.System<SharedGodmodeSystem>().EnableGodmode(crewman);
        });

        await pair.RunSeconds(seconds);

        var counts = (0, 0, 0);
        var state = string.Empty;
        await server.WaitPost(() =>
        {
            var subject = entMan.GetComponent<WGDreadSubjectComponent>(crewman);
            counts = (subject.Whispers, subject.Glimpses, subject.Pulses);
            var transforms = entMan.System<SharedTransformSystem>();
            var player = transforms.GetMapCoordinates(crewman);
            var stone = transforms.GetMapCoordinates(scion);
            var monolith = entMan.GetComponent<WGMonolithComponent>(scion);
            state = $"player {(player.Position - stone.Position).Length():F1} m from the stone (same map {player.MapId == stone.MapId}), "
                + $"grid {entMan.GetComponent<TransformComponent>(crewman).GridUid?.ToString() ?? "none"}, "
                + $"dead {entMan.System<MobStateSystem>().IsDead(crewman)}, remade {entMan.HasComponent<WGRemadeComponent>(crewman)}, "
                + $"stone at {monolith.Stage} ({monolith.Resonance:F0}), murmurs {subject.Murmurs}";
            entMan.DeleteEntity(scion);
        });
        return (counts, state);
    }

    [Test]
    public async Task TheCrescendoReachesAFarPlayerOnTheSameMapAndAnotherMap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });

        var same = await CountOver(pair, 100f, sameMap: true, away: 600f, seconds: 120f);
        Assert.That(same.Whispers + same.Glimpses + same.Pulses, Is.GreaterThan(0), "a far player on the Scion's map felt nothing at the Crescendo.");

        var elsewhere = await CountOver(pair, 100f, sameMap: false, away: 0f, seconds: 120f);
        Assert.That(elsewhere.Whispers + elsewhere.Glimpses + elsewhere.Pulses, Is.GreaterThan(0), "a player on another map felt nothing at the Crescendo.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyRaptureAndTheCrescendoReachAFarPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });

        var harvest = await CountOver(pair, 70f, sameMap: true, away: 600f, seconds: 120f);
        Assert.That(harvest, Is.EqualTo((0, 0, 0)), "Harvest reached a player 600 m off.");

        var off = await CountOver(pair, 100f, sameMap: true, away: 600f, seconds: 120f, sector: false);
        Assert.That(off, Is.EqualTo((0, 0, 0)), "the sector setting was off and the Crescendo still reached a far player.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheCrescendoIsFarMoreThanTheHymnBesideTheStone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });

        var quiet = await CountOver(pair, 5f, sameMap: true, away: 3f, seconds: 120f);
        Assert.That(quiet, Is.EqualTo((0, 0, 0)), "a quiet stone troubled a player.");

        // Six minutes each: in two the Crescendo's ~10 whispers fell to 5 or fewer about one run in twenty.
        var hymn = await CountOver(pair, 20f, sameMap: true, away: 3f, seconds: 360f);
        var (crescendo, state) = await CountAndDescribe(pair, 100f, sameMap: true, away: 3f, seconds: 360f);
        var hymnTotal = hymn.Whispers + hymn.Glimpses + hymn.Pulses;
        var crescendoTotal = crescendo.Whispers + crescendo.Glimpses + crescendo.Pulses;
        Assert.That(crescendoTotal, Is.GreaterThan(hymnTotal * 2 + 8), $"the Hymn gave {hymnTotal} and the Crescendo only {crescendoTotal}; {state}.");
        Assert.That(crescendo.Glimpses, Is.GreaterThan(2), $"the Crescendo showed almost no glimpses; {state}.");
        Assert.That(crescendo.Whispers, Is.GreaterThan(12), $"the Crescendo gave only {crescendo.Whispers} whispers; {state}.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AGlimpseAppearsOnTheClientForAMomentAndReducedMotionTurnsItOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid crewman = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            crewman = WGRemadeDirectorTest.SpawnCrewman(pair, At(map, 0, 0));
        });
        await pair.RunSeconds(1f);

        var glimpses = client.System<WGDreadGlimpseSystem>();
        var vision = client.System<WGDreadVisionSystem>();
        var before = 0;
        await client.WaitPost(() => before = glimpses.Shown);

        await server.WaitPost(() =>
        {
            var dread = entMan.System<WGDreadSystem>();
            dread.Glimpse(crewman, WGMonolithStage.Crescendo);
            dread.Pulse(crewman, 0.8f);
        });
        await pair.RunTicksSync(6);

        await client.WaitAssertion(() =>
        {
            Assert.That(glimpses.Shown, Is.EqualTo(before + 1), "the client never showed the glimpse.");
            Assert.That(vision.Spike, Is.GreaterThan(0f), "the pulse never reached the client's screen.");
            Assert.That(vision.Overlay.Wobble + vision.Overlay.Split + vision.Overlay.Vignette + vision.Overlay.Drain, Is.GreaterThan(0f),
                "the screen warp is not drawing a pulse.");
        });

        await pair.RunSeconds(2f);
        await client.WaitAssertion(() =>
        {
            Assert.That(glimpses.Showing, Is.Zero, "the glimpse stayed on screen.");
            Assert.That(vision.Spike, Is.Zero.Within(0.01f), "the pulse never faded.");
        });

        // Reduced motion: no flashes and no motion in the warp.
        await client.WaitPost(() => client.CfgMan.SetCVar(CCVars.ReducedMotion, true));
        await server.WaitPost(() =>
        {
            var dread = entMan.System<WGDreadSystem>();
            dread.Glimpse(crewman, WGMonolithStage.Crescendo);
            dread.Pulse(crewman, 0.8f);
        });
        await pair.RunTicksSync(6);
        await client.WaitAssertion(() =>
        {
            Assert.That(glimpses.Shown, Is.EqualTo(before + 1), "a glimpse showed with reduced motion on.");
            Assert.That(vision.Overlay.Wobble, Is.Zero, "the screen wobbled with reduced motion on.");
            Assert.That(vision.Overlay.Split, Is.Zero);
            Assert.That(vision.Overlay.Drain, Is.Zero);
            client.CfgMan.SetCVar(CCVars.ReducedMotion, false);
        });
        await pair.CleanReturnAsync();
    }

    private const string ShardProto = "WGMonolithShard";

    /// <summary>A Scion on a map of its own, one of its shards put by (or in the pocket of) the single player, and what the player felt.</summary>
    private static async Task<(int Whispers, int Murmurs, int Glimpses, int Pulses, float Bed)> CountShard(
        TestPair pair, float resonance, float shardAway, bool carried = false, bool sanctuary = false, float seconds = 120f)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var other = await pair.CreateTestMap();
        var map = await pair.CreateTestMap();
        EntityUid crewman = default, scion = default, shard = default;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGDreadCVars.Sector, false);
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entMan, At(other, 0, 0), resonance);
            crewman = WGRemadeDirectorTest.SpawnCrewman(pair, At(map, 0, 0));
            entMan.System<SharedGodmodeSystem>().EnableGodmode(crewman); // Or it cooks in the vacuum within four minutes.
            shard =entMan.SpawnAttachedTo(ShardProto, At(map, shardAway, 0));
            entMan.GetComponent<WGMonolithShardComponent>(shard).Parent = scion;
            if (sanctuary)
                entMan.AddComponent<WGRemadeSanctuaryComponent>(map.Grid.Owner);

            if (carried)
            {
                var containers = entMan.System<SharedContainerSystem>();
                var pocket = containers.EnsureContainer<ContainerSlot>(crewman, "wg_test_pocket");
                Assert.That(containers.Insert(shard, pocket), Is.True, "the shard wouldn't go in a pocket.");
            }
        });

        await pair.RunSeconds(seconds);

        var counts = (0, 0, 0, 0, 0f);
        await server.WaitPost(() =>
        {
            var subject = entMan.GetComponent<WGDreadSubjectComponent>(crewman);
            counts = (subject.Whispers, subject.Murmurs, subject.Glimpses, subject.Pulses, subject.Bed);
            if (sanctuary)
                entMan.RemoveComponent<WGRemadeSanctuaryComponent>(map.Grid.Owner);

            entMan.DeleteEntity(scion);
        });
        return counts;
    }

    private static int Total((int Whispers, int Murmurs, int Glimpses, int Pulses, float Bed) counts) =>
        counts.Whispers + counts.Murmurs + counts.Glimpses + counts.Pulses;

    [Test]
    public async Task AShardTroublesThoseNearItAndNobodyFarFromItAndStaysQuietNearAStation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });

        var far = await CountShard(pair, 70f, 15f);
        Assert.That(far, Is.EqualTo((0, 0, 0, 0, 0f)), "a shard 15 m off troubled the player.");

        // About 2.6 events a minute at 1 m: two minutes drew none once in ~180 runs, four make that ~1 in 30,000.
        var near = await CountShard(pair, 70f, 1f, seconds: 240f);
        Assert.That(Total(near), Is.GreaterThan(0), "a player 1 m from a Harvest shard felt nothing in four minutes.");
        Assert.That(near.Bed, Is.GreaterThan(0f), "the whisper bed never started beside a Harvest shard.");

        var carried = await CountShard(pair, 70f, 0f, carried: true);
        Assert.That(Total(carried), Is.GreaterThan(0), "a player carrying a Harvest shard felt nothing.");
        Assert.That(carried.Bed, Is.GreaterThan(near.Bed), "carrying a shard was no worse than standing beside it.");

        var quiet = await CountShard(pair, 5f, 0f, carried: true);
        Assert.That(quiet, Is.EqualTo((0, 0, 0, 0, 0f)), "a quiet Scion's shard troubled its carrier.");

        var station = await CountShard(pair, 70f, 0f, carried: true, sanctuary: true);
        Assert.That(station, Is.EqualTo((0, 0, 0, 0, 0f)), "a shard troubled someone on a sanctuary grid.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheCrescendoWhispersAlmostWithoutStopping()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid crewman = default, scion = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entMan, At(map, 0, 0), 100f);
            crewman = WGRemadeDirectorTest.SpawnCrewman(pair, At(map, 3, 0));
        });
        // Three minutes: about 16 a minute come on average, and one minute fell to 8 or fewer about one run in a hundred.
        await pair.RunSeconds(180f);

        await server.WaitAssertion(() =>
        {
            var subject = entMan.GetComponent<WGDreadSubjectComponent>(crewman);
            Assert.That(subject.Whispers + subject.Murmurs, Is.GreaterThan(24), $"{subject.Whispers} whispers and {subject.Murmurs} murmurs in three minutes at the Crescendo.");
            Assert.That(subject.Murmurs, Is.GreaterThan(subject.Whispers / 2), "murmurs don't add to the whispers.");
            entMan.DeleteEntity(scion);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheBedPlaysFromHarvestOnTheClientAndCannotBeEscapedAtTheCrescendo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var other = await pair.CreateTestMap();
        var map = await pair.CreateTestMap();
        EntityUid crewman = default, scion = default;
        var bed = client.System<WGDreadBedSystem>();

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGDreadCVars.Sector, true);
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entMan, At(other, 0, 0), 40f);
            crewman = WGRemadeDirectorTest.SpawnCrewman(pair, At(map, 0, 0));
        });
        await pair.RunSeconds(8f);

        await client.WaitAssertion(() =>
        {
            Assert.That(bed.Bed, Is.Zero, "the bed plays for a Growth stone.");
            Assert.That(bed.Playing, Is.Zero);
        });

        // The Crescendo, on another map entirely.
        await server.WaitPost(() => entMan.GetComponent<WGMonolithComponent>(scion).Resonance = 100f);
        await pair.RunSeconds(14f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGDreadSubjectComponent>(crewman).Bed, Is.GreaterThanOrEqualTo(0.5f),
                "a player on another map doesn't get the Crescendo bed.");
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(bed.Bed, Is.GreaterThan(0.3f), "the client never raised the bed.");
            Assert.That(bed.Playing, Is.GreaterThanOrEqualTo(2), "the client isn't playing the bed's layers.");
        });

        // Leaving the stone's reach lets it fade out.
        await server.WaitPost(() => entMan.DeleteEntity(scion));
        await pair.RunSeconds(25f);
        await client.WaitAssertion(() =>
        {
            Assert.That(bed.Bed, Is.LessThan(0.05f), "the bed never faded.");
            Assert.That(bed.Playing, Is.Zero, "the bed's streams stayed open.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Lights on the Scion's ship and the unbroken lights on another ship, counted after a span of time.</summary>
    private static async Task<(int Total, int Dark, int ElsewhereDark)> Darken(TestPair pair, float resonance, float seconds)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ours = new List<EntityUid>();
        var theirs = new List<EntityUid>();
        EntityUid scion = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            for (var x = -15; x <= 15; x += 3)
            {
                ours.Add(entMan.SpawnAttachedTo("PoweredSmallLight", At(map, x, -9)));
                ours.Add(entMan.SpawnAttachedTo("PoweredSmallLight", At(map, x, 9)));
            }

            // A second ship, nowhere near docked.
            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetLocalPosition(other.Owner, new Vector2(300f, 0f));
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 4; x++)
            {
                maps.SetTile(other.Owner, other.Comp, new Vector2i(x, 0), plating);
            }

            for (var x = 0; x < 3; x++)
            {
                theirs.Add(entMan.SpawnAttachedTo("PoweredSmallLight", new EntityCoordinates(other.Owner, new Vector2(x + 0.5f, 0.5f))));
            }

            scion = SpawnScion(entMan, At(map, 0, 0), resonance);
        });

        await pair.RunSeconds(seconds);

        var result = (0, 0, 0);
        await server.WaitPost(() =>
        {
            var lights = entMan.System<SharedPoweredLightSystem>();
            bool Dark(EntityUid light)
            {
                return lights.GetBulb(light) is not { } bulb || entMan.GetComponent<LightBulbComponent>(bulb).State != LightBulbState.Normal;
            }

            result = (ours.Count, ours.Count(Dark), theirs.Count(Dark));
            entMan.DeleteEntity(scion);
        });
        return result;
    }

    [Test]
    public async Task TheStoneBreaksLightsOnItsShipFromHarvestAndNotWhileQuiet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });

        var quiet = await Darken(pair, 5f, 40f);
        Assert.That(quiet.Dark, Is.Zero, "a quiet stone broke lights.");

        var growth = await Darken(pair, 40f, 40f);
        Assert.That(growth.Dark, Is.Zero, "a Growth stone broke lights.");

        var harvest = await Darken(pair, 60f, 40f);
        var rapture = await Darken(pair, 85f, 40f);
        var crescendo = await Darken(pair, 100f, 40f);

        Assert.That(harvest.Dark, Is.InRange(1, (int) Math.Ceiling(harvest.Total * WGDarknessSystem.DarkShare(WGMonolithStage.Harvest))),
            $"{harvest.Dark} of {harvest.Total} lights dark at Harvest: it should be a few.");
        Assert.That(rapture.Dark, Is.GreaterThan(harvest.Dark), $"Rapture broke {rapture.Dark} against Harvest's {harvest.Dark}.");
        Assert.That(rapture.Dark, Is.LessThanOrEqualTo((int) Math.Ceiling(rapture.Total * WGDarknessSystem.DarkShare(WGMonolithStage.Rapture))));
        Assert.That(crescendo.Dark, Is.GreaterThan(rapture.Dark), $"the Crescendo broke {crescendo.Dark} against Rapture's {rapture.Dark}.");
        Assert.That(crescendo.Dark, Is.GreaterThanOrEqualTo((int) (crescendo.Total * 0.7f)), $"only {crescendo.Dark} of {crescendo.Total} lights dark at the Crescendo.");
        Assert.That(harvest.ElsewhereDark + rapture.ElsewhereDark + crescendo.ElsewhereDark, Is.Zero, "the stone broke lights on a ship it isn't docked to.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheStoneBreaksTheLightsNearItFirstAndCrewCanReplaceThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var lights = new List<EntityUid>();
        EntityUid scion = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            for (var x = -20; x <= 20; x += 2)
            {
                lights.Add(entMan.SpawnAttachedTo("PoweredSmallLight", At(map, x, 12)));
            }

            scion = SpawnScion(entMan, At(map, 0, 0), 100f);
        });
        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            var system = entMan.System<SharedPoweredLightSystem>();
            bool Dark(EntityUid light) => system.GetBulb(light) is not { } bulb || entMan.GetComponent<LightBulbComponent>(bulb).State != LightBulbState.Normal;

            var transform = entMan.System<SharedTransformSystem>();
            var origin = transform.GetWorldPosition(scion);
            var darkOnes = lights.Where(Dark).ToList();
            Assert.That(darkOnes.Count, Is.GreaterThanOrEqualTo(3), "next to nothing broke in four seconds at the Crescendo.");
            var nearest = lights.OrderBy(l => (transform.GetWorldPosition(l) - origin).Length()).Take(lights.Count / 2).ToHashSet();
            Assert.That(darkOnes.Count(nearest.Contains), Is.GreaterThan(darkOnes.Count / 2), "the lights far from the stone went first.");
            Assert.That(darkOnes.Count, Is.LessThanOrEqualTo(12), $"{darkOnes.Count} lights broke in four seconds: the rate has no cap.");

            // Crew put new bulbs in.
            foreach (var light in darkOnes)
            {
                var bulb = system.GetBulb(light);
                if (bulb != null)
                    entMan.GetComponent<LightBulbComponent>(bulb.Value).State = LightBulbState.Normal;
            }
        });
        await pair.RunSeconds(20f);

        await server.WaitAssertion(() =>
        {
            var system = entMan.System<SharedPoweredLightSystem>();
            var again = lights.Count(light => system.GetBulb(light) is not { } bulb || entMan.GetComponent<LightBulbComponent>(bulb).State != LightBulbState.Normal);
            Assert.That(again, Is.GreaterThan(0), "the stone left replaced bulbs alone.");
            entMan.DeleteEntity(scion);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The files a sound can play: a path, or everything in a collection.</summary>
    private static IEnumerable<string> FilesOf(IPrototypeManager protos, SoundSpecifier sound)
    {
        switch (sound)
        {
            case SoundPathSpecifier path:
                yield return path.Path.ToString();
                break;
            case SoundCollectionSpecifier collection when collection.Collection is { } id:
                foreach (var file in protos.Index<SoundCollectionPrototype>(id).PickFiles)
                {
                    yield return file.ToString();
                }

                break;
        }
    }

    /// <summary>Sounds taken out of the dread pools for sounding comic or cartoonish.</summary>
    private static readonly string[] RemovedSounds =
    {
        "whisper_ghost_1", "whisper_ghost_2", "whisper_ghost_3", "menace_screech", "voice_i_see_you_1", "voice_i_see_you_2",
        "voice_im_here_1", "voice_im_here_2",
    };

    [Test]
    public async Task NoStockOrCartoonishSoundIsLeftInAnyDreadPool()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var protos = server.ProtoMan;
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            var pools = new Dictionary<string, List<string>>();
            foreach (var id in new[] { "WGDreadWhispers", "WGDreadVoices", "WGDreadMenace" })
            {
                pools[id] = FilesOf(protos, new SoundCollectionSpecifier(id)).ToList();
            }

            // What the false-sound trick can play, at every stage.
            var director = entMan.System<WGRemadeDirectorSystem>();
            foreach (var stage in Enum.GetValues<WGMonolithStage>())
            {
                var voices = director.FalseSoundPool(stage).SelectMany(sound => FilesOf(protos, sound)).Distinct().ToList();
                pools[$"false sounds at {stage}"] = voices;
            }

            var component = new WGRemadeDirectorComponent();
            pools["director fallback"] = FilesOf(protos, component.FalseSound).ToList();
            pools["director far cry"] = FilesOf(protos, component.FarCry).ToList();
            pools["director alarm"] = FilesOf(protos, component.AlarmSound).ToList();

            Assert.That(pools["WGDreadWhispers"], Has.Count.GreaterThanOrEqualTo(12), "the whisper pool is thin.");
            foreach (var (name, files) in pools)
            {
                if (!name.StartsWith("false sounds"))
                    Assert.That(files, Is.Not.Empty, $"{name} has no sounds.");

                foreach (var file in files)
                {
                    Assert.That(file, Does.StartWith("/Audio/_WG/Remade/"), $"{name} plays {file}, which isn't a DS13 Remade recording.");
                    Assert.That(resources.ContentFileExists(file), Is.True, $"{name} plays {file}, which doesn't exist.");
                    foreach (var removed in RemovedSounds)
                    {
                        Assert.That(file, Does.Not.Contain(removed), $"{name} still plays {file}.");
                    }
                }
            }

            foreach (var removed in RemovedSounds)
            {
                Assert.That(resources.ContentFileExists($"/Audio/_WG/Remade/dread/{removed}.ogg"), Is.False, $"{removed}.ogg is still on disk.");
            }

            // The whisper bed's layers all exist.
            foreach (var layer in WGDreadBedSystem.Layers)
            {
                Assert.That(resources.ContentFileExists(layer), Is.True, $"the bed's {layer} is missing.");
            }
        });
        await pair.CleanReturnAsync();
    }
}
