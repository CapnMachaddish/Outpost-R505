using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Newbie;
using Content.Server.Database;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Contracts;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Stories: per-character chapters reserved on the board, with progress saved between rounds.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGNewbieTagSystem _newbie = default!;
    [Dependency] private INetConfigurationManager _netConfig = default!;

    /// <summary>How long a chapter waits on the board before it is posted afresh.</summary>
    private static readonly TimeSpan ChapterLifetime = TimeSpan.FromHours(4);

    /// <summary>How soon to try again after a chapter could not be posted, such as when its world has no free site.</summary>
    private static readonly TimeSpan ChapterRetry = TimeSpan.FromSeconds(60);

    /// <summary>Chapters finished, by character and story.</summary>
    private readonly Dictionary<WGContractHolder, Dictionary<string, int>> _stories = new();

    /// <summary>Characters whose stored stories have been read this round, and those being read, by the number of the read.</summary>
    private readonly HashSet<WGContractHolder> _storiesLoaded = new();
    private readonly Dictionary<WGContractHolder, int> _storiesLoading = new();

    /// <summary>When a chapter that could not be posted may be tried again.</summary>
    private readonly Dictionary<(WGContractHolder, string), TimeSpan> _chapterRetry = new();

    private void ClearStories()
    {
        _stories.Clear();
        _storiesLoaded.Clear();
        _storiesLoading.Clear();
        _chapterRetry.Clear();
    }

    /// <summary>How many chapters of a story a character has finished.</summary>
    public int StoryChapters(WGContractHolder holder, string story)
    {
        return _stories.TryGetValue(holder, out var stories) ? stories.GetValueOrDefault(story) : 0;
    }

    /// <summary>Whether a player has left the new players' stories turned on in their options; true while they are away.</summary>
    public bool WantsNewcomerStories(WGContractHolder holder)
    {
        return SessionOf(holder) is not { } session || _netConfig.GetClientCVar(session.Channel, WGContractCVars.NewcomerStories);
    }

    /// <summary>Whether a story is one for new players that this player has turned off.</summary>
    private bool NewcomerStoryOff(WGContractHolder holder, WGContractStoryPrototype story)
    {
        return story.NewcomerHours > 0 && !WantsNewcomerStories(holder);
    }

    /// <summary>Whether a character's stored stories have been read this round.</summary>
    public bool StoriesLoaded(WGContractHolder holder) => _storiesLoaded.Contains(holder);

    /// <summary>The chapter of a story on the board or under way for a character, if there is one.</summary>
    public WGContract? ChapterFor(WGContractHolder holder, string story)
    {
        return _contracts.Values.FirstOrDefault(c => c.Story == story && c.ReservedFor == holder.User
                                                                       && c.ReservedCharacter == holder.Character);
    }

    /// <summary>Reads a character's place in each story, once per round, then posts their next chapters.</summary>
    public async Task LoadStories(WGContractHolder holder)
    {
        if (_storiesLoaded.Contains(holder) || _storiesLoading.ContainsKey(holder))
            return;

        var read = ++_reads;
        _storiesLoading[holder] = read;
        var generation = _generation;
        List<WGStoredContractStory> stored;
        try
        {
            // After every write already queued, a rename's move among them.
            await _saves;
            stored = await _db.GetContractStoriesAsync(holder.User, holder.Character);
        }
        catch (Exception e)
        {
            Log.Error($"Could not load contract stories for {holder.Character} ({holder.User}): {e}");
            if (generation == _generation)
                EndRead(_storiesLoading, holder, read);
            return;
        }

        // A rename this round moved the record and reads it again under the new name.
        if (generation != _generation || !EndRead(_storiesLoading, holder, read))
            return;

        _storiesLoaded.Add(holder);

        // A chapter finished before the read arrived counts as well as what was stored.
        var stories = _stories.GetOrNew(holder);
        var behind = stories.Where(pair => stored.All(row => row.Story != pair.Key || row.Chapters < pair.Value))
            .Select(pair => pair.Key)
            .ToList();
        foreach (var row in stored)
        {
            stories[row.Story] = Math.Max(stories.GetValueOrDefault(row.Story), row.Chapters);
        }

        foreach (var story in behind)
        {
            SaveStory(holder, story);
        }

        PostChapters(holder);
        _dirty = true;
    }

    /// <summary>Stores how far a character is through a story, once their stored stories have been read.</summary>
    private void SaveStory(WGContractHolder holder, string story)
    {
        if (_side.IsSide || !_storiesLoaded.Contains(holder))
            return;

        var chapters = StoryChapters(holder, story);
        var previous = _saves;
        _saves = Save();

        async Task Save()
        {
            await AfterSaves(previous);
            try
            {
                await _db.SetContractStoryAsync(holder.User, holder.Character, story, chapters);
            }
            catch (Exception e)
            {
                Log.Error($"Could not save contract story {story} for {holder.Character} ({holder.User}): {e}");
            }
        }
    }

    /// <summary>Whether a story is open to a character: started and unfinished, or theirs to start. Faction stories need membership.</summary>
    public bool StoryOpen(WGContractHolder holder, WGContractStoryPrototype story)
    {
        // A sector event is the whole board's, never one character's.
        if (story.Sector)
            return false;

        var done = StoryChapters(holder, story.ID);
        if (done >= story.Chapters.Count || NewcomerStoryOff(holder, story))
            return false;

        // An admin's story opens only once granted: its row is there, at no chapters done.
        if (story.Admin && !(_stories.TryGetValue(holder, out var granted) && granted.ContainsKey(story.ID)))
            return false;

        if (done == 0 && !StoryRequirementsMet(holder, story))
            return false;

        var contractor = _proto.Index(story.Contractor);
        if (contractor.Companies.Count > 0
            && (MobOf(holder) is not { } mob || CompOrNull<CompanyComponent>(mob)?.CompanyName.Id is not { } company
                || !contractor.Companies.Any(c => c.Id == company)))
            return false;

        if (done > 0 || story.NewcomerHours <= 0)
            return true;

        // Playtime loads after connecting; until it has, a newcomer's story waits for the next pass.
        return SessionOf(holder) is { } session && _newbie.TryGetPlaytime(session, out var playtime)
                                                && playtime.TotalHours < story.NewcomerHours;
    }

    /// <summary>Whether a character meets what a story asks before it opens: a rank with its contractor and stories finished.</summary>
    public bool StoryRequirementsMet(WGContractHolder holder, WGContractStoryPrototype story)
    {
        if (Standing(holder, story.Contractor) < story.Requires.From)
            return false;

        foreach (var before in story.Requires.After)
        {
            if (!_proto.TryIndex(before, out var earlier) || StoryChapters(holder, before) < earlier.Chapters.Count)
                return false;
        }

        return true;
    }

    /// <summary>Whether a character has finished a story.</summary>
    public bool StoryFinished(WGContractHolder holder, string story)
    {
        return _proto.TryIndex<WGContractStoryPrototype>(story, out var proto) && StoryChapters(holder, story) >= proto.Chapters.Count;
    }

    /// <summary>Gives a story's or chapter's rewards and tells the character.</summary>
    private void GiveStoryRewards(WGContractHolder holder, WGContractStoryPrototype story, WGContractStoryRewards rewards)
    {
        if (rewards.Empty)
            return;

        var name = Loc.GetString(story.Name);
        if (rewards.Thalers > 0)
        {
            Pay(holder, rewards.Thalers, name);
            Tell(holder, Loc.GetString("wg-contract-story-reward-thalers", ("story", name), ("pay", rewards.Thalers)));
        }

        foreach (var (contractor, points) in rewards.Standing)
        {
            AddStanding(holder, contractor, points, Loc.GetString("wg-contract-ledger-story", ("story", name)));
        }

        for (var i = 0; i < rewards.Favours; i++)
        {
            GrantFavour(holder, story.Contractor, Loc.GetString("wg-contract-favour-why-story", ("story", name)));
        }

        // Away from their body, as many who took part in a sector event are at its end: kept until they open a board.
        if (rewards.Items.Count > 0 && MobOf(holder) is null)
            _owedItems.GetOrNew(holder).AddRange(rewards.Items);
        else if (rewards.Items.Count > 0 && MobOf(holder) is { } mob)
        {
            var at = Transform(mob).Coordinates;
            foreach (var item in rewards.Items)
            {
                foreach (var spawned in SpawnCallInItems(item, at))
                {
                    _hands.PickupOrDrop(mob, spawned);
                }
            }

            Tell(holder, Loc.GetString("wg-contract-story-reward-items", ("story", name)));
        }
    }

    /// <summary>Posts the next chapter of each story open to a character in the round, where none is up already.</summary>
    private void PostChapters(WGContractHolder holder)
    {
        if (!_storiesLoaded.Contains(holder) || MobOf(holder) is null || BoardStation() is not { } board)
            return;

        // A chapter of a new players' story the player has turned off leaves the board; one already signed runs on.
        foreach (var offer in _contracts.Values.Where(c => c.Status == WGContractStatus.Offered && c.Story is { } id
                                                           && c.ReservedFor == holder.User && c.ReservedCharacter == holder.Character
                                                           && _proto.TryIndex<WGContractStoryPrototype>(id, out var story)
                                                           && NewcomerStoryOff(holder, story)).ToList())
        {
            ReleaseHeld(offer);
            _contracts.Remove(offer.Id);
            _dirty = true;
        }

        var now = _timing.CurTime;
        Dictionary<string, EntityUid>? homes = null;
        foreach (var story in _proto.EnumeratePrototypes<WGContractStoryPrototype>())
        {
            if (!StoryOpen(holder, story) || ChapterFor(holder, story.ID) != null
                || _chapterRetry.TryGetValue((holder, story.ID), out var retry) && now < retry)
                continue;

            var index = StoryChapters(holder, story.ID);
            if (!_proto.TryIndex(story.Chapters[index].Contract, out var template)
                || Build(template, homes ??= ContractorHomes(), board, now) is not { } offer)
            {
                _chapterRetry[(holder, story.ID)] = now + ChapterRetry;
                continue;
            }

            offer.ReservedFor = holder.User;
            offer.ReservedCharacter = holder.Character;
            offer.Story = story.ID;
            offer.Chapter = index;
            offer.Deadline = now + ChapterLifetime;
            _contracts[offer.Id] = offer;
            _dirty = true;
        }
    }

    /// <summary>Queues every character in the round whose stories have been read to have their next chapters posted.</summary>
    private void QueueChapters()
    {
        if (_chapterQueue.Count > 0)
            return;

        foreach (var holder in _storiesLoaded)
            _chapterQueue.Enqueue(holder);

        _chapterBatch = Math.Max(1, (_chapterQueue.Count + ChapterTicks - 1) / ChapterTicks);
    }

    /// <summary>Moves a character on after a chapter is done, and pays the story's reward after its last.</summary>
    private void AdvanceStory(WGContractHolder holder, WGContract chapter)
    {
        if (chapter.Story is not { } id || !_proto.TryIndex<WGContractStoryPrototype>(id, out var story))
            return;

        if (story.Sector)
        {
            AdvanceSectorStory(holder, chapter, story);
            return;
        }

        var stories = _stories.GetOrNew(holder);
        var before = stories.GetValueOrDefault(id);
        var done = Math.Max(before, Math.Min(chapter.Chapter + 1, story.Chapters.Count));
        stories[id] = done;
        if (_storiesLoaded.Contains(holder))
            SaveStory(holder, id);
        else
            _ = LoadStories(holder); // A missed read: merge this chapter with the stored row and save it.

        _chapterRetry.Remove((holder, id));
        if (chapter.Chapter < story.Chapters.Count && story.Chapters[chapter.Chapter] is { Debrief: { } debrief } finished)
            Tell(holder, Loc.GetString("wg-contract-story-debrief", ("story", Loc.GetString(story.Name)),
                ("title", Loc.GetString(finished.Title)), ("debrief", Loc.GetString(debrief))));

        if (before < done && chapter.Chapter < story.Chapters.Count)
        {
            GiveStoryRewards(holder, story, story.Chapters[chapter.Chapter].Rewards);
            var ev = new WGContractStoryChapterDoneEvent(holder, MobOf(holder), id, chapter.Chapter);
            RaiseLocalEvent(ref ev);
        }

        if (done >= story.Chapters.Count && before < done)
        {
            var paid = Pay(holder, story.Reward, Loc.GetString(story.Name));
            Tell(holder, Loc.GetString(paid ? "wg-contract-story-finished" : "wg-contract-story-finished-owed",
                ("story", Loc.GetString(story.Name)), ("reward", story.Reward)));
            GiveStoryRewards(holder, story, story.Rewards);
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"{holder.Character} ({holder.User}) finished contract story {id}, paid {story.Reward}");
            var finishedEv = new WGContractStoryFinishedEvent(holder, MobOf(holder), id);
            RaiseLocalEvent(ref finishedEv);
        }
        else if (done < story.Chapters.Count)
        {
            Tell(holder, Loc.GetString("wg-contract-story-next", ("story", Loc.GetString(story.Name)), ("chapter", done + 1),
                ("title", Loc.GetString(story.Chapters[done].Title))));
        }

        PostChapters(holder);
    }

    /// <summary>Sets how many chapters of a story a character has finished, for admins and tests, and posts the next.</summary>
    public void SetStoryChapters(WGContractHolder holder, string story, int chapters)
    {
        foreach (var offer in _contracts.Values.Where(c => c.Story == story && c.Status == WGContractStatus.Offered
                                                           && c.ReservedFor == holder.User && c.ReservedCharacter == holder.Character).ToList())
        {
            ReleaseHeld(offer);
            _contracts.Remove(offer.Id);
        }

        chapters = Math.Max(0, chapters);
        _stories.GetOrNew(holder)[story] = chapters;
        SaveStory(holder, story);
        _chapterRetry.Remove((holder, story));

        // A chapter under way from another place in the story is called off, so finishing it can't undo the change.
        foreach (var live in _contracts.Values.Where(c => c.Story == story && c.Status == WGContractStatus.Active && c.Chapter != chapters
                                                          && c.ReservedFor == holder.User && c.ReservedCharacter == holder.Character).ToList())
        {
            Void(live, "wg-contract-reason-story-moved");
        }

        PostChapters(holder);
        _dirty = true;
    }

    /// <summary>The stories a character has started, or may start, for the Stories tab.</summary>
    private void ViewStories(WGContractBoardState state, WGContractHolder holder)
    {
        foreach (var story in _proto.EnumeratePrototypes<WGContractStoryPrototype>().OrderBy(s => s.Order))
        {
            if (story.Sector)
            {
                ViewSectorStory(state, story);
                continue;
            }

            var done = StoryChapters(holder, story.ID);
            if (done == 0 && !StoryOpen(holder, story) || NewcomerStoryOff(holder, story))
                continue;

            var contractor = _proto.Index(story.Contractor);
            // A debrief is shown only for a chapter already done, as it can say what the chapter turned up.
            var chapters = story.Chapters.Select((c, i) => new WGContractChapterView(Loc.GetString(c.Title),
                i < done && c.Debrief is { } debrief ? Loc.GetString(debrief) : null)).ToList();
            state.Stories.Add(new WGContractStoryView(Loc.GetString(story.Name), Loc.GetString(contractor.Name), contractor.Color,
                Loc.GetString(story.Description), Loc.GetString(story.Ending), chapters, Math.Min(done, story.Chapters.Count))
            {
                Newcomer = story.NewcomerHours > 0,
                Art = story.Art,
            });
        }
    }
}
