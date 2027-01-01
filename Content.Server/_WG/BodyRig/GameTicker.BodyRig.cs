using Content.Server._WG.BodyRig;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.Shards;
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
        if (EntityManager.System<WGRoundSetupSystem>().IsSpawning(player))
            return false;

        // Nor is anybody spawned while it isn't known whether a body of theirs sleeps in a zone.
        var wanted = WGStillWanted(player);
        if (EntityManager.System<WGShardSystem>().HoldSpawn(player, () =>
            {
                if (wanted())
                    spawn();
            }))
        {
            return true;
        }

        if (EntityManager.System<BodyRigSystem>().IsReady(character))
            return false;

        if (_wgAwaitingBody.Add(player.UserId))
        {
            _chatManager.DispatchServerMessage(player, Loc.GetString("wg-body-rig-spawn-wait"));
            WGSpawnWithBody(player, character, spawn);
        }

        return true;
    }

    /// <summary>Tells later whether a player still waits as they do now, and hasn't left or begun to observe.</summary>
    private Func<bool> WGStillWanted(ICommonSession player)
    {
        var round = RoundId;
        var joined = UserHasJoinedGame(player);
        var attached = player.AttachedEntity;
        return () => RoundId == round
                     && player.Status != SessionStatus.Disconnected
                     && UserHasJoinedGame(player) == joined
                     && player.AttachedEntity == attached;
    }

    private async void WGSpawnWithBody(ICommonSession player, HumanoidCharacterProfile character, Action spawn)
    {
        var wanted = WGStillWanted(player);
        await EntityManager.System<BodyRigSystem>().TryGetBody(character.BodyRig!, wanted);
        _wgAwaitingBody.Remove(player.UserId);
        if (wanted())
            spawn();
    }
}
