using Content.Shared._WG.Subtle;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Enums;

namespace Content.Server._WG.Subtle;

/// <summary>
/// Performs an emote no ghost sees, for the living around the sender, on its tile, or one person in view. The chat
/// composer sends it; the first argument is the reach: <c>near</c>, <c>tile</c> or the target's entity id.
/// </summary>
[AnyCommand]
public sealed partial class SubtlerCommand : LocalizedEntityCommands
{
    [Dependency] private SubtleSystem _subtle = default!;

    public override string Command => "subtler";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        if (player.Status != SessionStatus.InGame)
            return;

        if (player.AttachedEntity is not { } playerEntity)
        {
            shell.WriteError(Loc.GetString("shell-must-be-attached-to-entity"));
            return;
        }

        var message = args.Length < 2 ? string.Empty : string.Join(" ", args, 1, args.Length - 1).Trim();
        if (string.IsNullOrEmpty(message))
        {
            shell.WriteLine(Help);
            return;
        }

        switch (args[0])
        {
            case WGSubtleTargets.NearWord:
                _subtle.TrySendSubtler(playerEntity, message, WGSubtlerReach.Near, null, player);
                break;

            case WGSubtleTargets.SameTileWord:
                _subtle.TrySendSubtler(playerEntity, message, WGSubtlerReach.SameTile, null, player);
                break;

            default:
                // An id that is no entity is a target that is gone; the system says so.
                EntityUid? target = null;
                if (NetEntity.TryParse(args[0], out var net) && EntityManager.TryGetEntity(net, out var uid))
                    target = uid;

                _subtle.TrySendSubtler(playerEntity, message, WGSubtlerReach.Person, target, player);
                break;
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(new[] { WGSubtleTargets.NearWord, WGSubtleTargets.SameTileWord }, Loc.GetString("cmd-subtler-hint-reach"))
            : CompletionResult.FromHint(Loc.GetString("cmd-subtler-hint"));
    }
}
