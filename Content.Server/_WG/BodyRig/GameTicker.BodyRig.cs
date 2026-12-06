using Content.Server._WG.BodyRig;
using Content.Server._WG.RoundSetup;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.GameTicking;

public sealed partial class GameTicker
{
    /// <summary>Players whose spawn waits for their custom body.</summary>
    private readonly HashSet<NetUserId> _wgAwaitingBody = new();

    /// <summary>
    /// Puts a spawn off until the character's custom body is read, so that a slow or failed read costs time rather than
    /// the body. False if there is nothing to wait for.
    /// </summary>
    private bool WGWaitForBody(ICommonSession player, HumanoidCharacterProfile character, Action spawn)
    {
        // A scenario spawns its crew there and then.
        if (EntityManager.System<BodyRigSystem>().IsReady(character)
            || EntityManager.System<WGRoundSetupSystem>().IsSpawning(player))
        {
            return false;
        }

        if (_wgAwaitingBody.Add(player.UserId))
        {
            _chatManager.DispatchServerMessage(player, Loc.GetString("wg-body-rig-spawn-wait"));
            WGSpawnWithBody(player, character, spawn);
        }

        return true;
    }

    private async void WGSpawnWithBody(ICommonSession player, HumanoidCharacterProfile character, Action spawn)
    {
        var round = RoundId;
        var joined = UserHasJoinedGame(player);
        var attached = player.AttachedEntity;
        bool Wanted() => RoundId == round
                         && player.Status != SessionStatus.Disconnected
                         && UserHasJoinedGame(player) == joined
                         && player.AttachedEntity == attached;

        await EntityManager.System<BodyRigSystem>().TryGetBody(character.BodyRig!, Wanted);
        _wgAwaitingBody.Remove(player.UserId);
        if (Wanted())
            spawn();
    }
}
