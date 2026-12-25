using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Content.Server._WG.Companies;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server.Symphony;

/// <summary>
/// Staff actions on player companies from the SSymphony panel: lock, unlock, warn, disburse and delete. The panel reads
/// companies straight from the wolfgate_company tables, but the game keeps them in memory, so every change comes through
/// here. Behind the admin API token.
/// </summary>
public sealed partial class SymphonyCompaniesSystem : EntitySystem
{
    /// <summary>POST runs one action on one company.</summary>
    public const string ActionPath = "/symphony/companies/action";

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGCompanySystem _companies = default!;

    /// <summary>
    /// The answer to each request by its id, kept until the server restarts so none is ever paid twice. Main thread only.
    /// </summary>
    private readonly SymphonyRequestLog<Answer> _answers = new();

    private sealed record Answer(HttpStatusCode Status, string? Error, string? Message, long Balance, bool Locked, List<WGCompanyStaffPaid> Paid);

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the work itself hops to the main thread.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        if (context.Url.AbsolutePath != ActionPath)
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;
        if (context.RequestMethod != HttpMethod.Post)
        {
            await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            return true;
        }

        ActionBody? body;
        try
        {
            body = await context.RequestBodyJsonAsync<ActionBody>();
        }
        catch (Exception)
        {
            body = null;
        }

        if (body is not { Id: > 0, Action: "lock" or "unlock" or "warn" or "disburse" or "delete", RequestId: { Length: > 0 and <= 64 },
                Payouts: not null })
        {
            await Respond(context, Refuse(HttpStatusCode.BadRequest, "bad_request",
                "Expected {\"id\", \"action\": \"lock|unlock|warn|disburse|delete\", \"request_id\", \"reason\", \"actor\", \"payouts\", \"remove\", \"forfeit\"}."));
            return true;
        }

        Answer answer;
        try
        {
            answer = await await _tasks.OnMainThread(() => Once(body));
        }
        catch (Exception e)
        {
            Log.Error($"Company action {body.Action} on {body.Id} failed: {e}");
            answer = Refuse(HttpStatusCode.InternalServerError, "failed", "The game failed partway. Check the company before trying again.");
            answer = await _tasks.OnMainThread(() => WithState(body.Id, answer));
        }

        await Respond(context, answer);
        return true;
    }

    /// <summary>Runs a request, or gives the answer it got when the panel sends it again.</summary>
    private Task<Answer> Once(ActionBody body)
    {
        // Who sends it doesn't matter: another member of staff may finish the same form.
        var contents = JsonSerializer.Serialize(new { body.Id, body.Action, body.Reason, body.Payouts, body.Remove, body.Forfeit });
        return _answers.Once(body.RequestId!, contents, () => Run(body), () => WithState(body.Id, Refuse(HttpStatusCode.Conflict,
            "request_changed", "This form was sent before with other contents, and that may have gone through. Check the company, then send it again.")));
    }

    private async Task<Answer> Run(ActionBody body)
    {
        var id = body.Id;
        var reason = body.Reason ?? "";
        var staff = string.IsNullOrWhiteSpace(body.Actor) ? "SSymphony" : $"SSymphony ({body.Actor.Trim()})";
        var paid = new List<WGCompanyStaffPaid>();
        WGCompanyStaffOutcome outcome;
        switch (body.Action)
        {
            case "lock":
            case "unlock":
                outcome = await _companies.StaffLock(id, body.Action == "lock", reason, staff);
                break;
            case "warn":
                outcome = await _companies.StaffWarn(id, reason, staff);
                break;
            case "disburse":
                var payouts = body.Payouts.Select(payout => new WGCompanyStaffPayout(payout.ProfileId, payout.Amount)).ToArray();
                (outcome, paid) = await _companies.StaffDisburse(id, payouts, body.Remove, reason, staff);
                break;
            default:
                outcome = await _companies.StaffDisband(id, body.Forfeit, reason, staff);
                break;
        }

        var refusal = outcome switch
        {
            WGCompanyStaffOutcome.Loading => Refuse(HttpStatusCode.Conflict, "loading", "The game is still loading companies or paying one out. Try again in a moment."),
            WGCompanyStaffOutcome.Missing => Refuse(HttpStatusCode.NotFound, "not_found", "The game has no such company. It may have been disbanded."),
            WGCompanyStaffOutcome.Invalid => Refuse(HttpStatusCode.BadRequest, "invalid", "The reason must be 1 to 500 characters on one line, and every amount above zero."),
            WGCompanyStaffOutcome.NotMember => Refuse(HttpStatusCode.Conflict, "not_member", "Someone in the payout is no longer a member."),
            WGCompanyStaffOutcome.Overdraw => Refuse(HttpStatusCode.Conflict, "overdraw", "The account doesn't hold that much any more."),
            WGCompanyStaffOutcome.HasBalance => Refuse(HttpStatusCode.Conflict, "has_balance", "The account still holds money."),
            WGCompanyStaffOutcome.Empty => Refuse(HttpStatusCode.Conflict, "empty", "The company has no members left, so it stays locked. Delete it once its money is dealt with."),
            _ => null,
        };
        // A payout that only partly landed is an answer, not a refusal: the panel shows who wasn't paid.
        return WithState(id, refusal ?? new Answer(HttpStatusCode.OK, null, null, 0, false, paid));
    }

    /// <summary>The answer with the company's balance and lock as they are now. Main thread only.</summary>
    private Answer WithState(int id, Answer answer) =>
        answer with { Balance = _companies.GetBalance(id) ?? 0, Locked = _companies.IsFrozen(id) ?? false };

    private static Answer Refuse(HttpStatusCode status, string error, string message) =>
        new(status, error, message, 0, false, new List<WGCompanyStaffPaid>());

    private static Task Respond(IStatusHandlerContext context, Answer answer)
    {
        var json = new JsonObject { ["symphony_module"] = SharedSymphony.ModuleVersion };
        if (answer.Error != null)
        {
            json["error"] = answer.Error;
            json["message"] = answer.Message;
        }

        var paid = new JsonArray();
        foreach (var share in answer.Paid)
        {
            paid.Add((JsonNode) new JsonObject
            {
                ["profile_id"] = share.ProfileId, ["name"] = share.Name, ["amount"] = share.Amount, ["paid"] = share.Paid,
            });
        }

        json["balance"] = answer.Balance;
        json["locked"] = answer.Locked;
        json["payouts"] = paid;
        return context.RespondJsonAsync(json, answer.Status);
    }

    private sealed class ActionBody
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("action")] public string? Action { get; set; }
        [JsonPropertyName("request_id")] public string? RequestId { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
        [JsonPropertyName("actor")] public string? Actor { get; set; }
        [JsonPropertyName("payouts")] public List<PayoutBody> Payouts { get; set; } = new();
        [JsonPropertyName("remove")] public long Remove { get; set; }
        [JsonPropertyName("forfeit")] public bool Forfeit { get; set; }
    }

    private sealed class PayoutBody
    {
        [JsonPropertyName("profile_id")] public int ProfileId { get; set; }
        [JsonPropertyName("amount")] public int Amount { get; set; }
    }
}
