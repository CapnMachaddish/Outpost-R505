using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Web;
using Content.Server._WG.Guidebook;
using Content.Server._WG.Guidebook.Account;
using Content.Server._WG.Guidebook.Editing;
using Content.Server.Database;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Utility;

namespace Content.Server.Symphony;

/// <summary>
/// How the SSymphony panel works with guidebook page edits: it lists them by status, opens one with its text, approves
/// or rejects one through the same path the game uses, marks revisions merged once the bot's pull request with them has
/// merged, and lists the live revisions the bot builds that pull request from. Its web editor checks a player, records
/// their licence agreement and sends their suggestion through the game's own checks. Behind the admin API token.
/// </summary>
public sealed partial class SymphonyGuidebookEditsSystem : EntitySystem
{
    /// <summary>GET lists revisions: <c>?status=pending&amp;page=EntryId&amp;limit=100</c>, all optional.</summary>
    public const string RevisionsPath = "/symphony/guidebook/revisions";

    /// <summary>GET one revision with its text: <c>?id=1</c>.</summary>
    public const string RevisionPath = "/symphony/guidebook/revision";

    /// <summary>POST approves or rejects a revision.</summary>
    public const string DecidePath = "/symphony/guidebook/decide";

    /// <summary>POST marks revisions merged.</summary>
    public const string MergedPath = "/symphony/guidebook/merged";

    /// <summary>GET lists the live revisions with their text and authors.</summary>
    public const string LivePath = "/symphony/guidebook/live";

    /// <summary>POST stores a suggestion written on the panel, after the checks one from the game gets.</summary>
    public const string SuggestPath = "/symphony/guidebook/suggest";

    /// <summary>GET whether a player may suggest an edit now: <c>?player=&lt;guid&gt;</c>.</summary>
    public const string EligibilityPath = "/symphony/guidebook/eligibility";

    /// <summary>POST records a player's one-time licence agreement, online or not.</summary>
    public const string LicensePath = "/symphony/guidebook/license";

    private const int DefaultLimit = 100;
    private const int MaxLimit = 500;
    private const string ErrorPrefix = "wg-guidebook-edit-error-";

    /// <summary>Refusals about the author or the page rather than the text: answered 403 <c>not_eligible</c>.</summary>
    private static readonly HashSet<string> NotEligibleReasons = new()
    {
        "disabled", "playtime", "daily", "loading", "license", "locked",
    };

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGGuideEditSystem _edits = default!;
    [Dependency] private WGGuidebookAccountSystem _account = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the work itself hops to the main thread.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path != RevisionsPath && path != RevisionPath && path != DecidePath && path != MergedPath && path != LivePath
            && path != SuggestPath && path != EligibilityPath && path != LicensePath)
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        var post = path is DecidePath or MergedPath or SuggestPath or LicensePath;
        if (context.RequestMethod != (post ? HttpMethod.Post : HttpMethod.Get))
        {
            await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            return true;
        }

        try
        {
            switch (path)
            {
                case RevisionsPath:
                    await RespondList(context);
                    break;
                case RevisionPath:
                    await RespondOne(context);
                    break;
                case DecidePath:
                    await RespondDecide(context);
                    break;
                case MergedPath:
                    await RespondMerged(context);
                    break;
                case SuggestPath:
                    await RespondSuggest(context);
                    break;
                case EligibilityPath:
                    await RespondEligibility(context);
                    break;
                case LicensePath:
                    await RespondLicense(context);
                    break;
                default:
                    await RespondLive(context);
                    break;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Guidebook edits endpoint {path} failed: {e}");
            await context.RespondErrorAsync(HttpStatusCode.InternalServerError);
        }

        return true;
    }

    private async Task RespondList(IStatusHandlerContext context)
    {
        var query = HttpUtility.ParseQueryString(context.Url.Query);
        var status = query["status"];
        var page = query["page"];
        var limit = DefaultLimit;
        if (query["limit"] is { } rawLimit
            && (!int.TryParse(rawLimit, NumberStyles.Integer, CultureInfo.InvariantCulture, out limit) || limit <= 0))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "limit must be a positive number.");
            return;
        }

        limit = Math.Min(limit, MaxLimit);
        var rows = await await _tasks.OnMainThread(() =>
            _db.GetGuidebookRevisionsAsync(string.IsNullOrEmpty(status) ? null : status, string.IsNullOrEmpty(page) ? null : page, limit));
        var paths = await _tasks.OnMainThread(() => PagePaths(rows.Select(r => r.Page)));

        var list = new JsonArray();
        foreach (var row in rows)
        {
            list.Add(new JsonObject
            {
                ["id"] = row.Id,
                ["page"] = row.Page,
                ["path"] = paths[row.Page]?.ToString(),
                ["format"] = Format(paths[row.Page]),
                ["author_user_id"] = row.AuthorUserId.ToString(),
                ["author_name"] = row.AuthorName,
                ["base_hash"] = row.BaseHash,
                ["summary"] = row.Summary,
                ["status"] = row.Status,
                ["reviewer_name"] = row.ReviewerName,
                ["created"] = Time(row.Created),
                ["reviewed"] = row.Reviewed is { } reviewed ? Time(reviewed) : null,
                ["live"] = row.Live,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["revisions"] = list,
        });
    }

    private async Task RespondOne(IStatusHandlerContext context)
    {
        var raw = HttpUtility.ParseQueryString(context.Url.Query)["id"];
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "Expected ?id=<revision number>.");
            return;
        }

        if (await await _tasks.OnMainThread(() => _edits.OpenForReviewAsync(id)) is not { } open)
        {
            await Refuse(context, HttpStatusCode.NotFound, "not_found", $"There is no revision #{id}.");
            return;
        }

        var rev = open.Revision;
        var pagePath = await _tasks.OnMainThread(() => _edits.PagePath(rev.Page));
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["id"] = rev.Id,
            ["page"] = rev.Page,
            ["path"] = pagePath?.ToString(),
            ["format"] = Format(pagePath),
            ["author_user_id"] = rev.AuthorUserId.ToString(),
            ["author_name"] = rev.AuthorName,
            ["base_hash"] = rev.BaseHash,
            ["text"] = rev.Text,
            ["summary"] = rev.Summary,
            ["status"] = rev.Status,
            ["reviewer_user_id"] = rev.ReviewerUserId?.ToString(),
            ["reviewer_name"] = rev.ReviewerName,
            ["review_note"] = rev.ReviewNote,
            ["created"] = Time(rev.Created),
            ["reviewed"] = rev.Reviewed is { } reviewed ? Time(reviewed) : null,
            ["live"] = rev.Live,
            ["shipped_hash"] = open.ShippedHash,
            ["stale"] = open.Stale,
        });
    }

    private async Task RespondDecide(IStatusHandlerContext context)
    {
        using var body = await ReadBody(context);
        if (body?.RootElement is not { ValueKind: JsonValueKind.Object } root
            || !root.TryGetProperty("id", out var idProp)
            || idProp.ValueKind != JsonValueKind.Number
            || !idProp.TryGetInt32(out var id)
            || !root.TryGetProperty("approve", out var approveProp)
            || approveProp.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !root.TryGetProperty("reviewer", out var reviewerProp)
            || reviewerProp.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(reviewerProp.GetString()))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request",
                "Expected {\"id\": 1, \"approve\": true, \"reviewer\": \"name\", \"reviewer_user_id\": \"<uuid, optional>\", \"note\": \"optional\"}.");
            return;
        }

        Guid? reviewerId = null;
        if (root.TryGetProperty("reviewer_user_id", out var userProp) && userProp.ValueKind == JsonValueKind.String)
        {
            if (!Guid.TryParse(userProp.GetString(), out var parsed))
            {
                await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "reviewer_user_id must be a user id.");
                return;
            }

            reviewerId = parsed;
        }

        var note = root.TryGetProperty("note", out var noteProp) && noteProp.ValueKind == JsonValueKind.String
            ? noteProp.GetString()
            : null;
        var approve = approveProp.GetBoolean();
        var reviewer = reviewerProp.GetString()!.Trim();

        var decision = await await _tasks.OnMainThread(() => _edits.DecideAsync(id, approve, reviewerId, reviewer, note));
        switch (decision.Outcome)
        {
            case WGGuideDecideOutcome.NotFound:
                await Refuse(context, HttpStatusCode.NotFound, "not_found", $"There is no revision #{id}.");
                return;
            case WGGuideDecideOutcome.Busy:
                await Refuse(context, HttpStatusCode.Conflict, "busy", $"Revision #{id} is being decided already.");
                return;
            case WGGuideDecideOutcome.Stale:
                await Refuse(context, HttpStatusCode.Conflict, "stale",
                    $"The page changed since revision #{id} was written. It is marked stale and can only be rejected.");
                return;
            case WGGuideDecideOutcome.WrongStatus:
                await Refuse(context, HttpStatusCode.Conflict, "wrong_status",
                    $"Revision #{id} is {decision.Status}, so it can't be {(approve ? "approved" : "rejected")}.");
                return;
        }

        Log.Info($"{reviewer} {(approve ? "approved" : "rejected")} guidebook edit #{id} from the panel");
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["id"] = id,
            ["status"] = decision.Status,
            ["live"] = decision.Live,
        });
    }

    private async Task RespondMerged(IStatusHandlerContext context)
    {
        using var body = await ReadBody(context);
        var ids = new List<int>();
        if (body?.RootElement is not { ValueKind: JsonValueKind.Object } root
            || !root.TryGetProperty("ids", out var idsProp)
            || idsProp.ValueKind != JsonValueKind.Array
            || !ReadIds(idsProp, ids)
            || ids.Count == 0)
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "Expected {\"ids\": [1, 2], \"actor\": \"optional\"}.");
            return;
        }

        var actor = root.TryGetProperty("actor", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
        var (merged, missing, retired) = await await _tasks.OnMainThread(() => _edits.MarkMergedAsync(ids));

        Log.Info($"{actor ?? "The panel"} marked guidebook edits {string.Join(", ", merged)} merged");
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["merged"] = ToArray(merged),
            ["missing"] = ToArray(missing),
            ["retired"] = ToArray(retired),
        });
    }

    private async Task RespondLive(IStatusHandlerContext context)
    {
        var rows = await await _tasks.OnMainThread(() => LiveAsync());
        var paths = await _tasks.OnMainThread(() => PagePaths(rows.Select(r => r.Revision.Page)));
        var list = new JsonArray();
        foreach (var (rev, status, authors) in rows)
        {
            var names = new JsonArray();
            foreach (var author in authors)
            {
                names.Add(new JsonObject { ["user_id"] = author.UserId.ToString(), ["name"] = author.Name });
            }

            list.Add(new JsonObject
            {
                ["id"] = rev.Id,
                ["page"] = rev.Page,
                ["path"] = paths[rev.Page]?.ToString(),
                ["format"] = Format(paths[rev.Page]),
                ["base_hash"] = rev.BaseHash,
                ["status"] = status,
                ["text"] = rev.Text,
                ["authors"] = names,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["revisions"] = list,
        });
    }

    private async Task RespondSuggest(IStatusHandlerContext context)
    {
        using var body = await ReadBody(context);
        if (body?.RootElement is not { ValueKind: JsonValueKind.Object } root
            || ReadString(root, "page") is not { Length: > 0 } page
            || ReadString(root, "base_hash") is not { } baseHash
            || ReadString(root, "text") is not { } text
            || ReadString(root, "summary") is not { } summary
            || !Guid.TryParse(ReadString(root, "author_user_id"), out var author)
            || ReadString(root, "author_name") is not { } authorName
            || string.IsNullOrWhiteSpace(authorName))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request",
                "Expected {\"page\": \"EntryId\", \"base_hash\": \"<16 hex>\", \"text\": \"...\", \"summary\": \"...\", \"author_user_id\": \"<uuid>\", \"author_name\": \"name\"}.");
            return;
        }

        if (!WGGuideTextHash.IsHash(baseHash))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request",
                "base_hash must be the page's content hash: 16 lowercase hex digits.");
            return;
        }

        var (id, error, message) = await await _tasks.OnMainThread(async () =>
        {
            var (stored, refused) = await _edits.SuggestFromPanelAsync(author, authorName.Trim(), page, baseHash, text, summary);
            return (stored, refused, refused == null ? null : Loc.GetString(refused));
        });

        if (error == null)
        {
            Log.Info($"{authorName} suggested guidebook edit #{id} to {page} from the panel");
            await context.RespondJsonAsync(new JsonObject
            {
                ["symphony_module"] = SharedSymphony.ModuleVersion,
                ["id"] = id,
                ["status"] = WGGuideRevisionStatusIds.Pending,
            });
            return;
        }

        var reason = Reason(error);
        if (NotEligibleReasons.Contains(reason))
        {
            await context.RespondJsonAsync(new JsonObject
            {
                ["error"] = "not_eligible",
                ["reason"] = reason,
                ["message"] = message,
            }, HttpStatusCode.Forbidden);
            return;
        }

        switch (reason)
        {
            case "busy":
                await Refuse(context, HttpStatusCode.Conflict, "busy", message!);
                return;
            case "stale":
                await Refuse(context, HttpStatusCode.Conflict, "stale", message!);
                return;
            case "failed":
                await Refuse(context, HttpStatusCode.InternalServerError, "failed", message!);
                return;
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["error"] = "bad_request",
            ["reason"] = reason,
            ["message"] = message,
        }, HttpStatusCode.BadRequest);
    }

    private async Task RespondEligibility(IStatusHandlerContext context)
    {
        if (!Guid.TryParse(HttpUtility.ParseQueryString(context.Url.Query)["player"], out var player))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "Expected ?player=<user id>.");
            return;
        }

        var (eligibility, message) = await await _tasks.OnMainThread(async () =>
        {
            var found = await _edits.EligibilityAsync(player);
            var refused = Refusal(found);
            return (found, refused == null ? null : Loc.GetString(refused));
        });

        var error = Refusal(eligibility);
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["player"] = player.ToString(),
            ["can_suggest"] = error == null,
            ["reason"] = error == null ? null : Reason(error),
            ["message"] = message,
            ["license_agreed"] = eligibility.LicenseAgreed,
            ["remaining_today"] = eligibility.Staff ? null : JsonValue.Create(eligibility.Remaining),
            ["minutes_left"] = eligibility.MinutesLeft,
            ["reviewer"] = eligibility.Reviewer,
            ["enabled"] = eligibility.Enabled,
        });
    }

    private async Task RespondLicense(IStatusHandlerContext context)
    {
        using var body = await ReadBody(context);
        if (body?.RootElement is not { ValueKind: JsonValueKind.Object } root
            || !Guid.TryParse(ReadString(root, "player"), out var player))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "Expected {\"player\": \"<user id>\"}.");
            return;
        }

        if (!await await _tasks.OnMainThread(() => _account.AgreeLicenseAsync(player)))
        {
            await Refuse(context, HttpStatusCode.InternalServerError, "failed", "The agreement couldn't be stored. Try again later.");
            return;
        }

        Log.Info($"Recorded the guidebook licence agreement of {player} from the panel");
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["player"] = player.ToString(),
            ["license_agreed"] = true,
        });
    }

    /// <summary>The Fluent id of the first check an account fails, licence included, or null when it may suggest.</summary>
    private static string? Refusal(WGGuideEditEligibility eligibility)
    {
        if (eligibility.Block != WGGuideEditBlock.None)
            return WGGuideEditSystem.BlockError(eligibility.Block);

        return eligibility.LicenseAgreed switch
        {
            true => null,
            null => "wg-guidebook-edit-error-loading",
            _ => "wg-guidebook-edit-error-license",
        };
    }

    /// <summary>A refusal's reason code: its Fluent id after <c>wg-guidebook-edit-error-</c>, such as <c>playtime</c>.</summary>
    private static string Reason(string error)
    {
        return error.StartsWith(ErrorPrefix, StringComparison.Ordinal) ? error.Substring(ErrorPrefix.Length) : error;
    }

    /// <summary>Each page's shipped file path, or null for a page with no guide entry. Main thread only.</summary>
    private Dictionary<string, ResPath?> PagePaths(IEnumerable<string> pages)
    {
        var paths = new Dictionary<string, ResPath?>();
        foreach (var page in pages)
        {
            paths.TryAdd(page, _edits.PagePath(page));
        }

        return paths;
    }

    /// <summary>The format of a page file, by its extension: <c>markdown</c> or <c>xml</c>.</summary>
    private static string? Format(ResPath? path)
    {
        if (path is not { } known)
            return null;

        return WGGuideMarkdown.IsMarkdownPath(known) ? "markdown" : "xml";
    }

    private static string? ReadString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
    }

    /// <summary>Each live revision with its status and the page's contributors.</summary>
    private async Task<List<(WGGuideLiveRevision Revision, string Status, List<WGGuideRevisionAuthor> Authors)>> LiveAsync()
    {
        var result = new List<(WGGuideLiveRevision, string, List<WGGuideRevisionAuthor>)>();
        foreach (var rev in await _db.GetGuidebookLiveRevisionsAsync())
        {
            var full = await _db.GetGuidebookRevisionAsync(rev.Id);
            result.Add((rev, full?.Status ?? string.Empty, await _edits.ContributorsAsync(rev.Page)));
        }

        return result;
    }

    private static bool ReadIds(JsonElement array, List<int> ids)
    {
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var id))
                return false;

            ids.Add(id);
        }

        return true;
    }

    private static JsonArray ToArray(IEnumerable<int> ids)
    {
        var array = new JsonArray();
        foreach (var id in ids)
        {
            array.Add(JsonValue.Create(id));
        }

        return array;
    }

    private static string Time(DateTime time)
    {
        return DateTime.SpecifyKind(time, DateTimeKind.Utc).ToString("o", CultureInfo.InvariantCulture);
    }

    private static async Task<JsonDocument?> ReadBody(IStatusHandlerContext context)
    {
        try
        {
            return await JsonDocument.ParseAsync(context.RequestBody);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Task Refuse(IStatusHandlerContext context, HttpStatusCode code, string error, string message)
    {
        return context.RespondJsonAsync(new JsonObject { ["error"] = error, ["message"] = message }, code);
    }
}
