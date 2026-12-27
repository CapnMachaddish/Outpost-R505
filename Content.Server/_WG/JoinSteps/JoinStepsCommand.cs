using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.JoinSteps;

/// <summary>Prints how many joins reached each step since the server started, and how many stopped there.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class JoinStepsCommand : LocalizedCommands
{
    [Dependency] private JoinStepsManager _steps = default!;

    public override string Command => "joinsteps";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        foreach (var step in Enum.GetValues<JoinStep>())
        {
            shell.WriteLine(Loc.GetString("cmd-joinsteps-line",
                ("step", Loc.GetString($"join-steps-{step}")),
                ("reached", _steps.Reached(step)),
                ("stopped", _steps.Stopped(step))));
        }

        shell.WriteLine(Loc.GetString("cmd-joinsteps-too-often", ("count", _steps.TooOften)));
    }
}
