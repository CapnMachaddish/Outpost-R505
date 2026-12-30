#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Contracts;
using Content.Server.Database;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Contracts;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Errands on foot, per-character story chapters, and sector events.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractStoryTest
{
    private const string Story = "WGTestStoryErrands";
    private const int StoryReward = 1000;
    private const string TsfStory = "WGTestStoryTsf";
    private const string SectorStory = "WGTestStorySector";
    private const string NewcomerStory = "WGTestStoryNewcomer";
    // As the sector story below pays: its reward at the end, and its first chapter's own.
    private const int SectorReward = 700;
    private const int SectorChapterPay = 200;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: wgContract
  id: WGTestStoryErrandOne
  contractor: WGContractorCaelPort
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContract
  id: WGTestStoryErrandTwo
  contractor: WGContractorCaelPort
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContractStory
  id: {Story}
  name: wg-contract-category-story
  description: wg-contract-stories-help
  ending: wg-contract-stories-finished
  contractor: WGContractorCaelPort
  reward: 1000
  art:
    texture: /Textures/_WG/Contracts/Map/verda.png
    at: 0.82, 0.4
    width: 150
  chapters:
  - contract: WGTestStoryErrandOne
    title: wg-contract-cael-errand-spares
    debrief: wg-contract-cael-errand-spares-brief
  - contract: WGTestStoryErrandTwo
    title: wg-contract-cael-errand-spares

- type: wgContract
  id: WGTestStoryTsfErrand
  contractor: WGContractorTSFRequisitions
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContractStory
  id: {TsfStory}
  name: wg-contract-category-story
  description: wg-contract-stories-help
  ending: wg-contract-stories-finished
  contractor: WGContractorTSFRequisitions
  chapters:
  - contract: WGTestStoryTsfErrand
    title: wg-contract-cael-errand-spares

- type: wgContract
  id: WGTestStoryNewcomerOne
  contractor: WGContractorCaelPort
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContract
  id: WGTestStoryNewcomerTwo
  contractor: WGContractorCaelPort
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContract
  id: WGTestStoryNewcomerThree
  contractor: WGContractorCaelPort
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContract
  id: WGTestStoryNewcomerFour
  contractor: WGContractorCaelPort
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

# Admin-only, so it opens only where the test sets it and never for other tests' players.
- type: wgContractStory
  id: {NewcomerStory}
  name: wg-contract-category-story
  description: wg-contract-stories-help
  ending: wg-contract-stories-finished
  contractor: WGContractorCaelPort
  newcomerHours: 100000
  admin: true
  chapters:
  - contract: WGTestStoryNewcomerOne
    title: wg-contract-cael-errand-spares
  - contract: WGTestStoryNewcomerTwo
    title: wg-contract-cael-errand-spares
  - contract: WGTestStoryNewcomerThree
    title: wg-contract-cael-errand-spares
  - contract: WGTestStoryNewcomerFour
    title: wg-contract-cael-errand-spares

- type: wgContract
  id: WGTestSectorErrandOne
  contractor: WGContractorCaelPort
  category: Errand
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContract
  id: WGTestSectorErrandTwo
  contractor: WGContractorCaelPort
  category: Errand
  tier: 5
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 500, 500
  minutes: 20
  weight: 0
  objective: !type:WGContractErrand
    package: WGContractParcel

- type: wgContractStory
  id: {SectorStory}
  name: wg-contract-category-story
  description: wg-contract-stories-help
  ending: wg-contract-stories-finished
  contractor: WGContractorCaelPort
  sector: true
  reward: 700
  chapters:
  - contract: WGTestSectorErrandOne
    title: wg-contract-cael-errand-spares
    copies: 2
    needed: 1
    rewards:
      thalers: 200
  - contract: WGTestSectorErrandTwo
    title: wg-contract-cael-errand-spares
";

    [Test]
    public async Task ErrandsAndStoriesRunOnFoot()
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid grid = default, board = default, farPad = default, mob = default, halcyonGrid = default;
        WGContractHolder holder = default;

        await server.WaitAssertion(() =>
        {
            // A long station: the board and its pad at one end, a second pad 26 m down the hall.
            var central = LongStation(server, map, "Frontier", out grid);
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(grid, 1.5f, 2.5f));
            entMan.SpawnAttachedTo("WGContractCargoPad", new EntityCoordinates(grid, 2.5f, 2.5f));
            farPad = entMan.SpawnAttachedTo("WGContractCargoPad", new EntityCoordinates(grid, 28.5f, 2.5f));
            Assert.That(contracts.BoardStation(), Is.EqualTo(central));

            // The Halcyon, with two of its own pads far apart, for the TSF's story.
            LongStation(server, map, "TSFMCHalcyon", out halcyonGrid, new Vector2(0f, 60f));
            entMan.SpawnAttachedTo("WGContractCargoPad", new EntityCoordinates(halcyonGrid, 2.5f, 2.5f));
            entMan.SpawnAttachedTo("WGContractCargoPad", new EntityCoordinates(halcyonGrid, 28.5f, 2.5f));

            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 3.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Errand Runner");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
        });

        // An errand: parcels go to the far pad, not the board's own, and count only once set down there.
        WGContract? errand = null;
        await server.WaitAssertion(() =>
        {
            errand = contracts.PostOffer("WGContractCaelErrandParcels");
            Assert.That(errand, Is.Not.Null, "A station with two pads did not post an errand.");
            Assert.That(contracts.TryAccept(mob, errand!.Id, board), Is.Null);
            Assert.That(errand.Pad, Is.EqualTo(farPad), "The errand was bound for the board's own pad.");
            Assert.That(errand.Items, Has.Count.EqualTo(errand.Count));

            // The pads are named by where they stand, and the PDA says which way the far one is.
            var padName = entMan.GetComponent<MetaDataComponent>(farPad).EntityName;
            Assert.That(padName, Does.EndWith("contract pad").And.Not.EqualTo("contract pad"), "The far pad was not named by its place.");
            xforms.SetCoordinates(mob, new EntityCoordinates(grid, 5.5f, 2.5f));
            var bearing = contracts.State(mob).Active.Single(v => v.Id == errand.Id).Bearing;
            Assert.That(bearing, Does.Contain("23 m east"), "The errand did not say which way its pad lies.");

            // Carried onto the pad: still on its way.
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(mob, errand.Items[0]), Is.True);
            xforms.SetCoordinates(mob, new EntityCoordinates(grid, 28.5f, 2.5f));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(errand!.Status, Is.EqualTo(WGContractStatus.Active), "A parcel still in hand counted as set down.");
            Assert.That(entMan.GetComponent<WGContractItemComponent>(errand.Items[0]).PadHinted, Is.True,
                "Its carrier was not told to set the parcel down on the pad.");
            foreach (var parcel in errand.Items.ToList())
            {
                entMan.System<SharedHandsSystem>().TryDrop(mob, parcel);
                xforms.SetCoordinates(parcel, new EntityCoordinates(grid, 28.5f, 2.5f));
            }
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(errand!.Status, Is.EqualTo(WGContractStatus.Completed), "Parcels set down on the far pad did not complete the errand.");
            xforms.SetCoordinates(mob, new EntityCoordinates(grid, 3.5f, 2.5f));
        });

        // The story: read from the database, then its first chapter waits for this character alone.
        await server.WaitPost(() => _ = contracts.LoadStories(holder));
        for (var i = 0; i < 60 && !contracts.StoriesLoaded(holder); i++)
        {
            await pair.RunTicksSync(5);
        }

        WGContract? chapter = null;
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.StoriesLoaded(holder), Is.True, "The character's stories were never read.");
            chapter = contracts.ChapterFor(holder, Story);
            Assert.That(chapter, Is.Not.Null, "The story's first chapter was not posted.");
            Assert.That(chapter!.Chapter, Is.EqualTo(0));
            Assert.That(chapter.Status, Is.EqualTo(WGContractStatus.Offered));
            Assert.That(contracts.Locked(new WGContractHolder(holder.User, "Someone Else"), chapter), Is.Not.Null,
                "Another character could take this character's chapter.");
            var state = contracts.State(mob);
            Assert.That(state.Offers.Any(o => o.Id == chapter.Id && o.Story != null && o.Chapter == 1 && o.Chapters == 2), Is.True,
                "The board did not show the chapter with its story.");
            Assert.That(state.Stories.Any(s => s.Chapters.Count == 2 && s.Done == 0), Is.True, "The Stories tab did not list the story.");
            Assert.That(state.Stories.Single(s => s.Chapters.Count == 2).Art?.Texture.ToString(), Is.EqualTo("/Textures/_WG/Contracts/Map/verda.png"),
                "The story's banner art did not reach the Stories tab.");
            Assert.That(state.Stories.Where(s => s.Chapters.Count == 2).All(s => s.Chapters.All(c => c.Debrief == null)), Is.True,
                "A debrief was shown before its chapter was done.");
            Assert.That(contracts.TryAccept(mob, chapter.Id, board), Is.Null);
        });
        await Deliver(pair, server, chapter!);

        // Done, the story moves on; an abandoned try at the next chapter puts it back on the board.
        WGContract? second = null;
        await server.WaitAssertion(() =>
        {
            Assert.That(chapter!.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(contracts.StoryChapters(holder, Story), Is.EqualTo(1));
            var story = contracts.State(mob).Stories.Single(s => s.Chapters.Count == 2 && s.Done == 1);
            Assert.That(story.Chapters[0].Debrief, Is.Not.Null.And.Not.Empty, "The finished chapter's debrief was not shown.");
            Assert.That(story.Chapters[1].Debrief, Is.Null, "The next chapter's debrief was shown before it was done.");
            second = contracts.ChapterFor(holder, Story);
            Assert.That(second, Is.Not.Null, "The next chapter was not posted.");
            Assert.That(second!.Chapter, Is.EqualTo(1));
            Assert.That(contracts.TryAccept(mob, second.Id, board), Is.Null);
            Assert.That(contracts.TryAbandon(holder, second.Id), Is.True);
            Assert.That(contracts.StoryChapters(holder, Story), Is.EqualTo(1), "Abandoning a chapter moved the story on.");
            var retry = contracts.ChapterFor(holder, Story);
            Assert.That(retry, Is.Not.Null, "An abandoned chapter was not offered again.");
            Assert.That(retry!.Id, Is.Not.EqualTo(second.Id));
            Assert.That(retry.Chapter, Is.EqualTo(1));
            second = retry;
            Assert.That(contracts.TryAccept(mob, second.Id, board), Is.Null);
        });
        await Deliver(pair, server, second!);

        // A faction story waits for its members: nothing until the character joins the TSF.
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.ChapterFor(holder, TsfStory), Is.Null, "A faction story was posted for a character outside the faction.");
            entMan.EnsureComponent<CompanyComponent>(mob).CompanyName = "TSF";
            contracts.SetStoryChapters(holder, TsfStory, 0);
            var tsf = contracts.ChapterFor(holder, TsfStory);
            Assert.That(tsf, Is.Not.Null, "A TSF member was not offered the TSF's story.");
            Assert.That(tsf!.Home, Is.Not.EqualTo(contracts.BoardStation()), "The TSF's errand was rolled for Central, not the Halcyon.");
            entMan.RemoveComponent<CompanyComponent>(mob);
        });

        // The last chapter finishes the story: no more chapters, its reward owed to a body with no bank, and stored.
        await server.WaitAssertion(() =>
        {
            Assert.That(second!.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(contracts.StoryChapters(holder, Story), Is.EqualTo(2));
            Assert.That(contracts.ChapterFor(holder, Story), Is.Null, "A finished story posted another chapter.");
            Assert.That(contracts.Owed(holder), Is.GreaterThanOrEqualTo(StoryReward), "The story's reward was not paid or owed.");
            Assert.That(contracts.State(mob).Stories.Any(s => s.Chapters.Count == 2 && s.Done == 2), Is.True);
        });
        await pair.RunTicksSync(30);
        var db = server.ResolveDependency<IServerDbManager>();
        var stored = await db.GetContractStoriesAsync(holder.User, holder.Character);
        Assert.That(stored.Any(s => s.Story == Story && s.Chapters == 2), Is.True, "The finished story was not stored.");

        // A new players' story leaves the board and the Stories tab when the option is off, and resumes when it is on.
        await server.WaitAssertion(() =>
        {
            contracts.SetStoryChapters(holder, NewcomerStory, 1);
            Assert.That(contracts.ChapterFor(holder, NewcomerStory)?.Chapter, Is.EqualTo(1), "A new players' story did not post its next chapter.");
        });
        await pair.Client.WaitPost(() => pair.Client.CfgMan.SetCVar(WGContractCVars.NewcomerStories, false));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.WantsNewcomerStories(holder), Is.False, "The server did not see the player's option.");
            contracts.SetStoryChapters(holder, NewcomerStory, 1);
            Assert.That(contracts.ChapterFor(holder, NewcomerStory), Is.Null, "A new players' story stayed on the board once turned off.");
            Assert.That(contracts.State(mob).Stories.Any(s => s.Chapters.Count == 4), Is.False, "A new players' story stayed on the Stories tab once turned off.");
        });
        await pair.Client.WaitPost(() => pair.Client.CfgMan.SetCVar(WGContractCVars.NewcomerStories, true));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            contracts.SetStoryChapters(holder, NewcomerStory, 1);
            Assert.That(contracts.ChapterFor(holder, NewcomerStory)?.Chapter, Is.EqualTo(1), "A new players' story did not come back where it was.");
            contracts.SetStoryChapters(holder, NewcomerStory, 4);
        });

        // A sector event: never a character's own, its first chapter goes up in two copies for anyone.
        WGContract? copy = null;
        var owedBefore = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.ChapterFor(holder, SectorStory), Is.Null, "A sector event was posted as a character's own story.");
            Assert.That(contracts.StartSectorStory(SectorStory), Is.True);
            var copies = contracts.All.Where(c => c.Story == SectorStory && c.Status == WGContractStatus.Offered).ToList();
            Assert.That(copies, Has.Count.EqualTo(2), "The sector event's chapter was not posted in its two copies.");
            Assert.That(copies.All(c => c.ReservedFor == null && c.Chapter == 0), Is.True, "A sector event's copy was kept for someone.");
            var view = contracts.State(mob).Stories.SingleOrDefault(s => s.Sector);
            Assert.That(view, Is.Not.Null, "The Stories tab did not show the running sector event.");
            Assert.That(view!.Progress, Is.Not.Null.And.Not.Empty);
            copy = copies[0];
            owedBefore = contracts.Owed(holder);
            Assert.That(contracts.TryAccept(mob, copy.Id, board), Is.Null);
        });
        await Deliver(pair, server, copy!);

        // One done is enough here: the other copy comes down and the next chapter goes up, once.
        await server.WaitAssertion(() =>
        {
            Assert.That(copy!.Status, Is.EqualTo(WGContractStatus.Completed));
            var running = contracts.SectorStories.Single(s => s.Story == SectorStory);
            Assert.That(running.Chapter, Is.EqualTo(1), "The sector event did not move on once enough was done.");
            Assert.That(running.Participants, Is.EqualTo(1));
            var waiting = contracts.All.Where(c => c.Story == SectorStory && c.Status == WGContractStatus.Offered).ToList();
            Assert.That(waiting, Has.Count.EqualTo(1), "The first chapter's spare copy stayed up, or the next went up twice.");
            Assert.That(waiting[0].Chapter, Is.EqualTo(1));
            Assert.That(contracts.Locked(holder, waiting[0], mob), Is.Null, "A sector event's tier 5 chapter was closed to a newcomer.");
            Assert.That(contracts.Owed(holder) - owedBefore, Is.GreaterThanOrEqualTo(SectorChapterPay), "The chapter's own reward was not paid.");

            // An admin moves it on: it ends, and everyone who took part shares the reward.
            owedBefore = contracts.Owed(holder);
            Assert.That(contracts.AdvanceSectorStory(SectorStory), Is.True);
            Assert.That(contracts.SectorStories.Any(s => s.Story == SectorStory), Is.False, "A finished sector event kept running.");
            Assert.That(contracts.All.Any(c => c.Story == SectorStory && c.Status == WGContractStatus.Offered), Is.False,
                "A finished sector event left work on the board.");
            Assert.That(contracts.Owed(holder) - owedBefore, Is.EqualTo(SectorReward), "Who took part was not paid the event's reward.");
            Assert.That(contracts.StopSectorStory(SectorStory), Is.False);

            // Run again, for the shift to end part way through.
            Assert.That(contracts.StartSectorStory(SectorStory), Is.True);
            copy = contracts.All.First(c => c.Story == SectorStory && c.Status == WGContractStatus.Offered);
            Assert.That(contracts.TryAccept(mob, copy.Id, board), Is.Null);
        });
        await Deliver(pair, server, copy!);

        // The shift ends with one of two chapters closed: who took part is paid half the reward, and the summary says so.
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.SectorStories.Single(s => s.Story == SectorStory).Chapter, Is.EqualTo(1));
            owedBefore = contracts.Owed(holder);
            var end = new Content.Server.GameTicking.RoundEndTextAppendEvent();
            entMan.EventBus.RaiseEvent(EventSource.Local, end);
            Assert.That(contracts.Owed(holder) - owedBefore, Is.EqualTo(SectorReward / 2), "A sector event cut short paid the wrong share.");
            Assert.That(end.Text, Does.Contain("1 of 2"), "The round-end summary did not say how far the sector event got.");
            Assert.That(contracts.SectorStories, Is.Empty);
            Assert.That(contracts.All.Any(c => c.Story == SectorStory && c.Status == WGContractStatus.Offered), Is.False);

            // An admin's own offer: the template's work under their title, briefing, pay and time, in two copies.
            var custom = contracts.PostCustom("WGContractCaelErrandParcels",
                new WGContractCustomOffer("The convoy's mail", "Sort what the convoy left.", 12345, 33, 2));
            Assert.That(custom, Has.Count.EqualTo(2), "The admin's offer was not posted in two copies.");
            var view = contracts.State(mob).Offers.Single(o => o.Id == custom[0].Id);
            Assert.That(view.Title, Is.EqualTo("The convoy's mail"));
            Assert.That(view.Briefing, Is.EqualTo("Sort what the convoy left."));
            Assert.That(custom[0].Reward, Is.EqualTo(12345));
            Assert.That(custom[0].Duration, Is.EqualTo(TimeSpan.FromMinutes(33)));
            var kept = contracts.PostCustom("WGContractCaelErrandParcels", new WGContractCustomOffer(null, null, 0, 0), holder);
            Assert.That(kept, Has.Count.EqualTo(1));
            Assert.That(contracts.Title(kept[0]), Is.Not.EqualTo("The convoy's mail"), "A blank title did not keep the template's.");
            Assert.That(contracts.Locked(new WGContractHolder(holder.User, "Someone Else"), kept[0]), Is.Not.Null,
                "An offer kept for one character was open to another.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Sets an errand's parcels down on its pad and waits for the board to see it.</summary>
    private static async Task Deliver(TestPair pair, RobustIntegrationTest.ServerIntegrationInstance server, WGContract contract)
    {
        await server.WaitAssertion(() =>
        {
            Assert.That(contract.Pad, Is.Not.Null);
            var xforms = server.EntMan.System<SharedTransformSystem>();
            var pad = server.EntMan.GetComponent<TransformComponent>(contract.Pad!.Value).Coordinates;
            foreach (var parcel in contract.Items.ToList())
            {
                xforms.SetCoordinates(parcel, pad);
            }
        });
        await pair.RunTicksSync(90);
    }

    /// <summary>A station 32 tiles long and 5 wide, named as the round names the given map.</summary>
    private static EntityUid LongStation(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map, string gameMap,
        out EntityUid grid, Vector2 position = default)
    {
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var created = maps.CreateGridEntity(map.MapId);
        for (var x = 0; x < 32; x++)
        {
            for (var y = 0; y < 5; y++)
            {
                maps.SetTile(created.Owner, created.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        grid = created.Owner;
        entMan.System<SharedTransformSystem>().SetLocalPosition(created.Owner, position);
        var proto = server.ProtoMan.Index<GameMapPrototype>(gameMap);
        return entMan.System<StationSystem>().InitializeNewStation(proto.Stations.Values.First(), new[] { created.Owner }, proto.MapName);
    }
}
