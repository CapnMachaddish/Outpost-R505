using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Log;

namespace Content.Server.Symphony;

/// <summary>
/// What this build carries on top of its branch. A test merge build made through the publish workflow ships
/// Resources/Symphony/testmerges.json, written by Tools/_WG/Ci/test_merge.py: the pull requests merged before packaging,
/// and any that were asked for but did not merge. Read once at startup; a build without the file has none.
/// </summary>
public static class SymphonyTestMerges
{
    /// <summary>The stamp test_merge.py writes into Resources.</summary>
    public const string StampPath = "/Symphony/testmerges.json";

    /// <summary>A pull request merged into this build, with its Markdown description when the stamp carries one.</summary>
    public sealed record Merged(
        [property: JsonPropertyName("number")] int Number,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("author")] string Author,
        [property: JsonPropertyName("sha")] string Sha,
        [property: JsonPropertyName("url")] string Url,
        [property: JsonPropertyName("body")] string? Body = null,
        [property: JsonPropertyName("truncated")] bool Truncated = false);

    /// <summary>A pull request asked for but not merged, with why.</summary>
    public sealed record Failed(
        [property: JsonPropertyName("number")] int Number,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("reason")] string Reason);

    private sealed class Stamp
    {
        [JsonPropertyName("base")] public string? Base { get; set; }
        [JsonPropertyName("built_at")] public string? BuiltAt { get; set; }
        [JsonPropertyName("merged")] public List<Merged>? Merged { get; set; }
        [JsonPropertyName("failed")] public List<Failed>? Failed { get; set; }
    }

    private static readonly object Gate = new();
    private static bool _loaded;
    private static IReadOnlyList<Merged> _merged = Array.Empty<Merged>();
    private static IReadOnlyList<Failed> _failed = Array.Empty<Failed>();
    private static string _base = "";

    /// <summary>Pull requests merged into this build.</summary>
    public static IReadOnlyList<Merged> MergedPullRequests
    {
        get { lock (Gate) return _merged; }
    }

    /// <summary>Pull requests that were asked for but did not merge.</summary>
    public static IReadOnlyList<Failed> FailedPullRequests
    {
        get { lock (Gate) return _failed; }
    }

    /// <summary>
    /// The list as the status host reports it under symphony_test_merges. Built fresh per request: a JsonNode
    /// cannot sit in two documents, and the status handler runs off the main thread, so it only reads what
    /// <see cref="Load"/> left here.
    /// </summary>
    public static JsonNode StatusJson()
    {
        IReadOnlyList<Merged> mergedList;
        IReadOnlyList<Failed> failedList;
        string baseSha;
        lock (Gate)
        {
            mergedList = _merged;
            failedList = _failed;
            baseSha = _base;
        }

        return ToJson(baseSha, mergedList, failedList, Detail.Full);
    }

    /// <summary>The same list in at most this many bytes of JSON, as far as dropping detail can get it there.</summary>
    public static JsonNode StatusJson(int maxBytes)
    {
        lock (Gate)
            return Fit(_base, _merged, _failed, maxBytes);
    }

    /// <summary>How much is said of each pull request, most first.</summary>
    private enum Detail
    {
        Full,
        TitleAndUrl,
        ShortTitle,
        Number,
    }

    private const int ShortTitleLength = 40;

    /// <summary>
    /// The list with the most detail that fits. When not even the bare numbers do, it is cut short and "omitted" says
    /// how many pull requests were left out.
    /// </summary>
    public static JsonObject Fit(string baseSha, IReadOnlyList<Merged> merged, IReadOnlyList<Failed> failed, int maxBytes)
    {
        for (var detail = Detail.Full; detail < Detail.Number; detail++)
        {
            var json = ToJson(baseSha, merged, failed, detail);
            if (Size(json) <= maxBytes)
                return json;
        }

        var numbers = ToJson(baseSha, merged, failed, Detail.Number);
        var mergedNumbers = numbers["merged"]!.AsArray();
        var failedNumbers = numbers["failed"]!.AsArray();
        var omitted = 0;
        while (Size(numbers) > maxBytes && mergedNumbers.Count + failedNumbers.Count > 0)
        {
            // What did not merge is not running, so it goes first.
            var list = failedNumbers.Count > 0 ? failedNumbers : mergedNumbers;
            list.RemoveAt(list.Count - 1);
            numbers["omitted"] = ++omitted;
        }

        return numbers;
    }

    /// <summary>Bytes the node takes in a response.</summary>
    public static int Size(JsonNode json)
    {
        return Encoding.UTF8.GetByteCount(json.ToJsonString());
    }

    private static JsonObject ToJson(string baseSha, IReadOnlyList<Merged> mergedList, IReadOnlyList<Failed> failedList, Detail detail)
    {
        var merged = new JsonArray();
        foreach (var pr in mergedList)
        {
            var entry = new JsonObject { ["number"] = pr.Number };
            if (detail < Detail.Number)
                entry["title"] = Title(pr.Title, detail);
            if (detail == Detail.Full)
            {
                entry["author"] = pr.Author;
                entry["sha"] = pr.Sha;
            }

            if (detail <= Detail.TitleAndUrl)
                entry["url"] = pr.Url;
            merged.Add(entry);
        }

        var failed = new JsonArray();
        foreach (var pr in failedList)
        {
            var entry = new JsonObject { ["number"] = pr.Number };
            if (detail < Detail.Number)
            {
                entry["title"] = Title(pr.Title, detail);
                entry["reason"] = pr.Reason;
            }

            failed.Add(entry);
        }

        return new JsonObject { ["base"] = baseSha, ["merged"] = merged, ["failed"] = failed };
    }

    private static string Title(string title, Detail detail)
    {
        if (detail < Detail.ShortTitle || title.Length <= ShortTitleLength)
            return title;

        // Never between the two halves of an emoji.
        var cut = ShortTitleLength - 3;
        if (char.IsHighSurrogate(title[cut - 1]))
            cut--;
        return title[..cut] + "...";
    }

    /// <summary>
    /// Reads the stamp once, from the main thread at startup: IoC and the resource manager are not for the status
    /// host's thread, which only ever reads the result.
    /// </summary>
    public static void Load(IResourceManager resources, ISawmill sawmill)
    {
        lock (Gate)
        {
            if (_loaded)
                return;
            _loaded = true;
            if (!resources.ContentFileExists(StampPath))
                return;

            try
            {
                var stamp = JsonSerializer.Deserialize<Stamp>(resources.ContentFileReadAllText(StampPath));
                _merged = stamp?.Merged?.Where(pr => pr.Number > 0).ToList() ?? new List<Merged>();
                _failed = stamp?.Failed?.Where(pr => pr.Number > 0).ToList() ?? new List<Failed>();
                _base = stamp?.Base ?? "";
                sawmill.Info($"Test merge build: {_merged.Count} merged, {_failed.Count} skipped");
            }
            catch (Exception e)
            {
                sawmill.Error($"Could not read {StampPath}: {e.Message}");
            }
        }
    }
}

/// <summary>
/// Tells players what is test merged, the way TGS does: once at round start to everyone, and to each player as
/// they join the lobby. Silent on a build with nothing merged.
/// </summary>
public sealed partial class SymphonyTestMergeSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IResourceManager _resources = default!;

    public override void Initialize()
    {
        base.Initialize();
        // Here, on the main thread, and not lazily from the status host: that thread has no IoC to resolve with.
        SymphonyTestMerges.Load(_resources, Log);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnPlayerJoinedLobby);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound || SymphonyTestMerges.MergedPullRequests.Count == 0)
            return;
        _chat.DispatchServerAnnouncement(Message());
    }

    private void OnPlayerJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        if (SymphonyTestMerges.MergedPullRequests.Count == 0)
            return;
        _chat.DispatchServerMessage(ev.PlayerSession, Message());
    }

    private string Message()
    {
        var merged = SymphonyTestMerges.MergedPullRequests;
        var list = string.Join(", ", merged.Select(pr => Loc.GetString("symphony-test-merge-entry",
            ("number", pr.Number), ("title", pr.Title), ("author", pr.Author))));
        return Loc.GetString("symphony-test-merges-active", ("count", merged.Count), ("list", list));
    }
}
