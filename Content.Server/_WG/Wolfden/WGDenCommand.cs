using System.Linq;
using Content.Server._WG.PlanetCities;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Administration;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden;

/// <summary>Shows the hub, builds another, goes there, and stirs or calms its stone.</summary>
[AdminCommand(AdminFlags.Server)]
public sealed partial class WGDenCommand : LocalizedEntityCommands
{
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    private const string SubShow = "show";
    private const string SubRenew = "renew";
    private const string SubTp = "tp";
    private const string SubStir = "stir";
    private const string SubCalm = "calm";

    /// <summary>A month.</summary>
    private const float MostMinutes = 60 * 24 * 31;

    /// <summary>Stands for whatever the number gives.</summary>
    private const string Any = "any";

    private static readonly string[] Subcommands = { SubShow, SubRenew, SubTp, SubStir, SubCalm };

    /// <inheritdoc/>
    public override string Command => WolfgateAdminCommands.Den;

    /// <inheritdoc/>
    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        switch (args)
        {
            case [SubShow]:
                Show(shell);
                return;
            case [SubRenew]:
                Renew(shell, Any, Any, 0);
                return;
            case [SubRenew, var form]:
                Renew(shell, form, Any, 0);
                return;
            case [SubRenew, var form, var folk]:
                Renew(shell, form, folk, 0);
                return;
            case [SubRenew, var form, var folk, var text] when int.TryParse(text, out var number) && number > 0:
                Renew(shell, form, folk, number);
                return;
            case [SubTp]:
                if (shell.Player?.AttachedEntity is not { } body || !_den.Arrive(body))
                    shell.WriteError(Loc.GetString("cmd-wgden-no-hub"));
                return;
            case [SubStir, var cause, var text] when float.TryParse(text, out var strength) && strength > 0:
                Stir(shell, cause, strength, null);
                return;
            case [SubStir, var cause, var text, var time] when float.TryParse(text, out var strength) && strength > 0
                                                            && float.TryParse(time, out var minutes) && minutes is > 0 and <= MostMinutes:
                Stir(shell, cause, strength, minutes);
                return;
            case [SubCalm, var cause]:
                if (!_den.Calm(cause))
                {
                    shell.WriteError(Loc.GetString("cmd-wgden-no-cause", ("cause", cause)));
                    return;
                }

                shell.WriteLine(Loc.GetString("cmd-wgden-calmed", ("cause", cause)));
                Note(shell, $"took away why the hub's stone stirs: {cause}");
                return;
            default:
                shell.WriteError(Loc.GetString("cmd-wgden-invalid-args"));
                shell.WriteLine(Help);
                return;
        }
    }

    private void Show(IConsoleShell shell)
    {
        if (_den.Hub is { } hub)
            shell.WriteLine(Loc.GetString("cmd-wgden-hub", ("form", hub.Form.Id), ("folk", $"{hub.Folk}"), ("number", $"{hub.Number}"), ("season", $"{hub.Season}")));
        else
            shell.WriteLine(Loc.GetString("cmd-wgden-no-hub"));
        if (_den.Building is { } next)
            shell.WriteLine(Loc.GetString("cmd-wgden-building", ("form", next.Form.Id), ("folk", $"{next.Folk}"), ("number", $"{next.Number}")));
        foreach (var cause in _den.Causes)
        {
            shell.WriteLine(Loc.GetString("cmd-wgden-cause", ("cause", cause.Name), ("strength", $"{cause.Strength:0.##}")));
        }
    }

    private void Renew(IConsoleShell shell, string form, string folk, int number)
    {
        WGHubFolk? who = null;
        if (folk != Any)
        {
            if (!WGDenSystem.TryParseFolk(folk, out var wanted))
            {
                shell.WriteError(Loc.GetString("cmd-wgden-invalid-args"));
                return;
            }

            who = wanted;
        }

        if (!_den.Renew(form == Any ? (ProtoId<WGHubFormPrototype>?) null : new ProtoId<WGHubFormPrototype>(form), who, number))
        {
            shell.WriteError(Loc.GetString("cmd-wgden-refused"));
            return;
        }

        Show(shell);
        Note(shell, $"is having the hub replaced by {_den.Building}");
    }

    private void Stir(IConsoleShell shell, string cause, float strength, float? minutes)
    {
        _den.Stir(cause, strength, minutes is { } some ? TimeSpan.FromMinutes(some) : null);
        shell.WriteLine(Loc.GetString("cmd-wgden-cause", ("cause", cause), ("strength", $"{strength:0.##}")));
        Note(shell, $"gave the hub's stone a reason to stir: {cause}, strength {strength:0.##}, for {minutes?.ToString("0.#") ?? "any number of"} minutes");
    }

    private void Note(IConsoleShell shell, string what)
    {
        _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{shell.Player?.Name ?? "The console"} {what}");
    }

    /// <inheritdoc/>
    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args switch
        {
            [_] => CompletionResult.FromHintOptions(Subcommands, Loc.GetString("cmd-wgden-hint-sub")),
            [SubRenew, _] => CompletionResult.FromHintOptions(_den.Buildable().Select(form => form.ID).Prepend(Any), Loc.GetString("cmd-wgden-hint-form")),
            [SubRenew, _, _] => CompletionResult.FromHintOptions(Enum.GetNames<WGHubFolk>().Prepend(Any), Loc.GetString("cmd-wgden-hint-folk")),
            [SubRenew, _, _, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgden-hint-number")),
            [SubStir or SubCalm, _] => CompletionResult.FromHintOptions(_den.Causes.Select(cause => cause.Name), Loc.GetString("cmd-wgden-hint-cause")),
            [SubStir, _, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgden-hint-strength")),
            [SubStir, _, _, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgden-hint-minutes")),
            _ => CompletionResult.Empty,
        };
    }
}