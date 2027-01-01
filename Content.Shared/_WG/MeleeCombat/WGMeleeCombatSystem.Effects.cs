using System.Numerics;
using Robust.Shared.Player;

namespace Content.Shared._WG.MeleeCombat;

public sealed partial class WGMeleeCombatSystem
{
    [Dependency] private ISharedPlayerManager _player = default!;

    /// <summary>
    /// Has every client near <paramref name="subject"/> draw a melee effect. The client of <paramref name="predictor"/>,
    /// whose input set it off, draws its own as it predicts and is left out of the server's send. With no predictor, as
    /// for a shot or a shove that only the server sees land, the server sends it to everyone.
    /// </summary>
    private void Effect(WGMeleeEffect effect, EntityUid subject, EntityUid? other, EntityUid? weapon, EntityUid? predictor,
        Vector2 direction = default)
    {
        if (_net.IsClient && (predictor == null || !_timing.IsFirstTimePredicted || _player.LocalEntity != predictor))
            return;

        var ev = new WGMeleeEffectEvent(effect, GetNetEntity(subject), GetNetEntity(other), GetNetEntity(weapon),
            direction);
        if (_net.IsServer)
        {
            var filter = Filter.Pvs(subject, entityManager: EntityManager);
            if (predictor is { } excluded)
                filter.RemovePlayerByAttachedEntity(excluded);
            RaiseNetworkEvent(ev, filter);
        }
        else
            RaiseLocalEvent(ev);
    }

    /// <summary>The way a body faces, as a world vector.</summary>
    private Vector2 Facing(EntityUid uid)
    {
        return _transform.GetWorldRotation(uid).ToWorldVec();
    }
}
