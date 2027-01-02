using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Content.Server._WG.Boards;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server.Symphony;

/// <summary>
/// The boards for the SSymphony panel: pages that the game describes and the panel draws. Behind the admin API token.
/// </summary>
public sealed partial class SymphonyBoardsSystem : EntitySystem
{
    /// <summary>GET lists the boards as they are now.</summary>
    public const string BoardsPath = "/symphony/boards";

    /// <summary>POST does one action of a board.</summary>
    public const string ActPath = "/symphony/boards/act";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private WGBoardSystem _boards = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the boards belong to the main one.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path is not (BoardsPath or ActPath))
            return false;

        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        switch (path)
        {
            case BoardsPath when context.RequestMethod == HttpMethod.Get:
                await context.RespondJsonAsync(new BoardsResponse { Boards = await _tasks.OnMainThread(_boards.Draw) });
                break;
            case ActPath when context.RequestMethod == HttpMethod.Post:
                await ActAsync(context);
                break;
            default:
                await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
                break;
        }

        return true;
    }

    private async Task ActAsync(IStatusHandlerContext context)
    {
        ActBody? body = null;
        try
        {
            body = await context.RequestBodyJsonAsync<ActBody>();
        }
        catch (Exception)
        {
            // Not JSON, which is answered below.
        }

        if (body is not { Actor: { Length: > 0 } actor, Board: { } board, Action: { } action })
        {
            await context.RespondAsync("expected {\"actor\": \"name\", \"board\": \"id\", \"action\": \"id\", \"row\": \"id\", \"values\": {}}", HttpStatusCode.BadRequest);
            return;
        }

        var doing = await _tasks.OnMainThread(() => _boards.Act(actor, board, action, body.Row ?? "", body.Values ?? new Dictionary<string, string>()));
        await context.RespondJsonAsync(await doing);
    }

    private sealed class ActBody
    {
        [JsonPropertyName("actor")] public string? Actor { get; set; }
        [JsonPropertyName("board")] public string? Board { get; set; }
        [JsonPropertyName("action")] public string? Action { get; set; }
        [JsonPropertyName("row")] public string? Row { get; set; }
        [JsonPropertyName("values")] public Dictionary<string, string>? Values { get; set; }
    }

    private sealed class BoardsResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; } = SharedSymphony.ModuleVersion;
        [JsonPropertyName("boards")] public List<WGBoard> Boards { get; set; } = new();
    }
}
