using System.Linq;
using Content.Server.GameTicking;
using Content.Shared._WG.Contracts;
using Content.Shared.Database;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Sector events: admin-run stories whose chapters post in copies for anyone; participants share the reward. Per round.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>A running sector event: the chapter under way, how many of its copies are done, and who has taken part.</summary>
    private sealed class SectorStory
    {
        public int Chapter;
        public int Completions;
        public readonly HashSet<WGContractHolder> Participants = new();

        /// <summary>The chapter this run started at, so a shift cut short pays only for the chapters closed in it.</summary>
        public int Start;

        /// <summary>When more copies may be tried, after one the round could not give.</summary>
        public TimeSpan RetryAt;
    }

    private readonly Dictionary<string, SectorStory> _sectorStories = new();

    /// <summary>Sector events finished this round, kept so a copy still under way at the end earns its part.</summary>
    private readonly Dictionary<string, SectorStory> _sectorFinished = new();

    private void InitializeSectorStories()
    {
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndText);
    }

    /// <summary>Whether a contract is a copy of a sector event's chapter, open to anyone whatever its tier.</summary>
    private bool IsSectorCopy(WGContract contract)
    {
        return contract.Story is { } id && contract.ReservedFor == null
                                       && _proto.TryIndex<WGContractStoryPrototype>(id, out var story) && story.Sector;
    }

    /// <summary>The shift ends with a sector event still running: the summary says how far it got.</summary>
    private void OnRoundEndText(RoundEndTextAppendEvent ev)
    {
        foreach (var line in SettleSectorStories())
        {
            ev.AddLine(line);
        }
    }

    /// <summary>Pays participants of running sector events their share and ends them. Returns a summary line each.</summary>
    private List<string> SettleSectorStories()
    {
        var lines = new List<string>();
        foreach (var (id, state) in _sectorStories.ToList())
        {
            if (!_proto.TryIndex<WGContractStoryPrototype>(id, out var story) || story.Chapters.Count == 0)
                continue;

            var closed = Math.Clamp(state.Chapter - state.Start, 0, story.Chapters.Count);
            var share = story.Reward * closed / story.Chapters.Count;
            foreach (var holder in state.Participants)
            {
                if (share <= 0)
                    break;

                Pay(holder, share, Loc.GetString(story.Name));
                Tell(holder, Loc.GetString("wg-contract-sector-story-cut-short-paid", ("story", Loc.GetString(story.Name)), ("pay", share)));
            }

            lines.Add(Loc.GetString("wg-contract-sector-story-round-end", ("story", Loc.GetString(story.Name)),
                ("done", Math.Min(state.Chapter, story.Chapters.Count)), ("count", story.Chapters.Count), ("people", state.Participants.Count)));
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Sector story {id} ended with the shift at chapter {state.Chapter}, {state.Participants.Count} paid {share} each");
            ClearSectorOffers(id);
            _sectorStories.Remove(id);
        }

        return lines;
    }

    /// <summary>The sector events running this round, with the chapter under way and how many of it are done.</summary>
    public IEnumerable<(string Story, int Chapter, int Completions, int Participants)> SectorStories =>
        _sectorStories.Select(pair => (pair.Key, pair.Value.Chapter, pair.Value.Completions, pair.Value.Participants.Count));

    /// <summary>Starts a sector event at a chapter, posting its copies and saying so. False if it isn't one, or the chapter is out of range.</summary>
    public bool StartSectorStory(string id, int chapter = 0)
    {
        if (!_proto.TryIndex<WGContractStoryPrototype>(id, out var story) || !story.Sector || chapter < 0 || chapter >= story.Chapters.Count)
            return false;

        ClearSectorOffers(id);
        _sectorFinished.Remove(id);
        var state = _sectorStories.GetOrNew(id);
        state.Chapter = chapter;
        state.Start = chapter;
        state.Completions = 0;
        AnnounceSectorChapter(story, chapter);
        TopUpSectorStory(story, state);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"Sector story {id} started at chapter {chapter}");
        _dirty = true;
        return true;
    }

    /// <summary>Ends a sector event early: its waiting copies come down; copies already taken run on but count for nothing.</summary>
    public bool StopSectorStory(string id)
    {
        if (!_sectorStories.Remove(id))
            return false;

        ClearSectorOffers(id);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"Sector story {id} stopped");
        _dirty = true;
        return true;
    }

    /// <summary>Moves a sector event on to its next chapter now, as if enough were done. False if it isn't running.</summary>
    public bool AdvanceSectorStory(string id)
    {
        if (!_sectorStories.TryGetValue(id, out var state) || !_proto.TryIndex<WGContractStoryPrototype>(id, out var story))
            return false;

        MoveSectorOn(story, state);
        return true;
    }

    /// <summary>Counts a finished copy toward its chapter; late copies still pay but don't count.</summary>
    private void AdvanceSectorStory(WGContractHolder holder, WGContract chapter, WGContractStoryPrototype story)
    {
        if (chapter.Chapter >= story.Chapters.Count)
            return;

        if (!_sectorStories.TryGetValue(story.ID, out var state))
        {
            // Finished while this copy was under way: it still earns its part, and the event's reward if it hadn't yet.
            if (_sectorFinished.TryGetValue(story.ID, out var over))
            {
                GiveSectorChapter(holder, chapter, story);
                if (over.Participants.Add(holder))
                    PaySectorReward(holder, story, over);
            }

            return;
        }

        if (chapter.Chapter > state.Chapter)
            return;

        state.Participants.Add(holder);
        GiveSectorChapter(holder, chapter, story);
        if (chapter.Chapter < state.Chapter)
            return;

        state.Completions++;
        var needed = Math.Max(1, story.Chapters[chapter.Chapter].Needed);
        if (state.Completions >= needed)
            MoveSectorOn(story, state);
        else
            TopUpSectorStory(story, state);

        _dirty = true;
    }

    /// <summary>Closes the chapter under way, says so, and posts the next, or finishes the event and rewards who took part.</summary>
    private void MoveSectorOn(WGContractStoryPrototype story, SectorStory state)
    {
        var done = state.Chapter;
        ClearSectorOffers(story.ID);
        _market.Radio(story.Chapters[done].Done is { } line
            ? Loc.GetString(line)
            : Loc.GetString("wg-contract-sector-story-chapter-done", ("story", Loc.GetString(story.Name)),
                ("title", Loc.GetString(story.Chapters[done].Title))));

        state.Chapter++;
        state.Completions = 0;
        var finished = state.Chapter >= story.Chapters.Count;
        var ev = new WGContractSectorStoryEvent(story.ID, done, finished);
        RaiseLocalEvent(ref ev);
        if (!finished)
        {
            AnnounceSectorChapter(story, state.Chapter);
            TopUpSectorStory(story, state);
            return;
        }

        _market.Radio(Loc.GetString("wg-contract-sector-story-finished", ("story", Loc.GetString(story.Name)),
            ("count", state.Participants.Count)));
        foreach (var holder in state.Participants)
        {
            PaySectorReward(holder, story, state);
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium, $"Sector story {story.ID} finished with {state.Participants.Count} taking part");
        _sectorStories.Remove(story.ID);
        _sectorFinished[story.ID] = state;
    }

    /// <summary>A sector copy's own part: its chapter's rewards and debrief.</summary>
    private void GiveSectorChapter(WGContractHolder holder, WGContract chapter, WGContractStoryPrototype story)
    {
        var finished = story.Chapters[chapter.Chapter];
        GiveStoryRewards(holder, story, finished.Rewards);
        if (finished.Debrief is { } debrief)
            Tell(holder, Loc.GetString("wg-contract-story-debrief", ("story", Loc.GetString(story.Name)),
                ("title", Loc.GetString(finished.Title)), ("debrief", Loc.GetString(debrief))));
    }

    /// <summary>A participant's share for the chapters run since the event last started, so a resumed event doesn't pay twice.</summary>
    private void PaySectorReward(WGContractHolder holder, WGContractStoryPrototype story, SectorStory state)
    {
        var count = story.Chapters.Count;
        var reward = count == 0 ? 0 : story.Reward * Math.Clamp(count - state.Start, 0, count) / count;
        if (reward > 0)
        {
            var paid = Pay(holder, reward, Loc.GetString(story.Name));
            Tell(holder, Loc.GetString(paid ? "wg-contract-story-finished" : "wg-contract-story-finished-owed",
                ("story", Loc.GetString(story.Name)), ("reward", reward)));
        }

        GiveStoryRewards(holder, story, story.Rewards);
    }

    private void AnnounceSectorChapter(WGContractStoryPrototype story, int chapter)
    {
        _market.Radio(story.Chapters[chapter].Announce is { } line
            ? Loc.GetString(line)
            : Loc.GetString("wg-contract-sector-story-chapter", ("story", Loc.GetString(story.Name)), ("chapter", chapter + 1),
                ("title", Loc.GetString(story.Chapters[chapter].Title))));
    }

    /// <summary>Keeps a sector event's chapter up on the board in as many copies as it asks, counting those taken.</summary>
    private void TopUpSectorStory(WGContractStoryPrototype story, SectorStory state)
    {
        if (BoardStation() is not { } board || state.Chapter >= story.Chapters.Count
            || !_proto.TryIndex(story.Chapters[state.Chapter].Contract, out var template))
            return;

        var up = _contracts.Values.Count(c => c.Story == story.ID && c.Chapter == state.Chapter && c.ReservedFor == null
                                              && c.Status is WGContractStatus.Offered or WGContractStatus.Active);
        var now = _timing.CurTime;
        var homes = ContractorHomes();
        for (var i = up; i < Math.Max(1, story.Chapters[state.Chapter].Copies); i++)
        {
            if (Build(template, homes, board, now) is not { } offer)
            {
                state.RetryAt = now + OfferRetry;
                break;
            }

            offer.Story = story.ID;
            offer.Chapter = state.Chapter;
            offer.Deadline = now + ChapterLifetime;
            _contracts[offer.Id] = offer;
        }

        _dirty = true;
    }

    /// <summary>Tops up every running sector event, for copies that ran out on the board.</summary>
    private void TopUpSectorStories(TimeSpan now)
    {
        foreach (var (id, state) in _sectorStories)
        {
            if (now >= state.RetryAt && _proto.TryIndex<WGContractStoryPrototype>(id, out var story))
                TopUpSectorStory(story, state);
        }
    }

    /// <summary>Takes a sector event's waiting copies off the board.</summary>
    private void ClearSectorOffers(string id)
    {
        foreach (var offer in _contracts.Values.Where(c => c.Story == id && c.ReservedFor == null && c.Status == WGContractStatus.Offered).ToList())
        {
            ReleaseHeld(offer);
            _contracts.Remove(offer.Id);
        }
    }

    /// <summary>A running sector event on the Stories tab, for everyone: its chapters and how far the current one is.</summary>
    private void ViewSectorStory(WGContractBoardState board, WGContractStoryPrototype story)
    {
        if (!_sectorStories.TryGetValue(story.ID, out var state))
            return;

        var contractor = _proto.Index(story.Contractor);
        var chapters = story.Chapters.Select((c, i) => new WGContractChapterView(Loc.GetString(c.Title),
            i < state.Chapter && c.Debrief is { } debrief ? Loc.GetString(debrief) : null)).ToList();
        board.Stories.Insert(0, new WGContractStoryView(Loc.GetString(story.Name), Loc.GetString(contractor.Name), contractor.Color,
            Loc.GetString(story.Description), Loc.GetString(story.Ending), chapters, Math.Min(state.Chapter, story.Chapters.Count))
        {
            Art = story.Art,
            Sector = true,
            Progress = Loc.GetString("wg-contract-sector-story-progress", ("done", state.Completions),
                ("needed", Math.Max(1, story.Chapters[Math.Min(state.Chapter, story.Chapters.Count - 1)].Needed))),
        });
    }
}
