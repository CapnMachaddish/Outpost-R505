using Content.Server._Corvax.Respawn;
using Content.Server._WG.Augments; // WOLFGATE(Augments)
using Content.Server.Administration.Managers; // WOLFGATE(Respawn)
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Server.Popups; // WOLFGATE(Respawn)
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared._NF.CCVar;
using Content.Shared.Popups; // WOLFGATE(Respawn)
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._NF.Commands;

[AnyCommand()]
public sealed partial class GhostRespawnCommand : IConsoleCommand
{
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IEntitySystemManager _entity = default!;
    [Dependency] private IAdminManager _admin = default!; // WOLFGATE(Respawn)

    public string Command => "ghostrespawn";
    public string Description => "Allows the player to return to the lobby if they've been dead long enough, allowing re-entering the round AS ANOTHER CHARACTER.";
    public string Help => $"{Command}";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!_configurationManager.GetCVar(NFCCVars.RespawnEnabled))
        {
            shell.WriteLine("Respawning is disabled, ask an admin to respawn you.");
            return;
        }

        if (shell.Player is null)
        {
            shell.WriteLine("You cannot run this from the console!");
            return;
        }

        if (shell.Player.AttachedEntity is null)
        {
            shell.WriteLine("You cannot run this in the lobby, or without an entity.");
            return;
        }

        if (!_entityManager.TryGetComponent<GhostComponent>(shell.Player.AttachedEntity, out var ghost))
        {
            shell.WriteLine("You are not a ghost.");
            return;
        }

        var respawnResetTime = _entity.GetEntitySystem<RespawnSystem>().GetRespawnTime(shell.Player.UserId);

        if (respawnResetTime is not null && !_admin.IsAdmin(shell.Player)) // WOLFGATE(Respawn): admins skip the respawn timer
        {
            if (_gameTiming.CurTime < respawnResetTime.Value)
            {
                var timeLeft = (respawnResetTime.Value - _gameTiming.CurTime).TotalSeconds;
                shell.WriteLine($"You haven't been dead long enough. You can respawn in {timeLeft} seconds.");
                // WOLFGATE(Respawn) START: the button runs this command, and nobody saw the refusal in the console
                _entity.GetEntitySystem<PopupSystem>().PopupCursor(
                    Loc.GetString("wg-respawn-too-early", ("seconds", (int) Math.Ceiling(timeLeft))), shell.Player, PopupType.Medium);
                // WOLFGATE END
                return;
            }
        }

        _entity.GetEntitySystem<WGAugmentSystem>().ForfeitAugments(shell.Player); // WOLFGATE(Augments): respawning instead of cryo loses the character's augments
        var gameTicker = _entityManager.EntitySysManager.GetEntitySystem<GameTicker>();
        gameTicker.Respawn(shell.Player);
    }
}
