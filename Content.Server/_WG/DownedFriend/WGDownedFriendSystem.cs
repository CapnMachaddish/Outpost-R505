using System.Numerics;
using Content.Shared._WG.DownedFriend;
using Content.Shared._WG.Stealth;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mind;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Server._WG.DownedFriend;

/// <summary>Looks for the nearest downed friend of each body with the sense, once a second.</summary>
public sealed partial class WGDownedFriendSystem : SharedWGDownedFriendSystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>The way is rounded to this many parts of a full turn.</summary>
    private const int Ways = 16;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGDownedFriendSenseComponent>();
        while (query.MoveNext(out var uid, out var sense))
        {
            if (sense.Friends.Count > 0 || sense.Felt != null)
                Feel((uid, sense));
        }
    }

    /// <summary>Sets who a body feels for: their bodies and the players in them. An empty list ends it.</summary>
    public void SetFriends(Entity<WGDownedFriendSenseComponent?> ent, Dictionary<EntityUid, NetUserId> friends)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.Friends = new Dictionary<EntityUid, NetUserId>(friends);
        Feel((ent, ent.Comp));
    }

    private void Feel(Entity<WGDownedFriendSenseComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent);
        EntityUid? felt = null;
        var offset = Vector2.Zero;
        var best = ent.Comp.Range;
        if (!IsDowned(ent) && !HasComp<SleepingComponent>(ent))
        {
            foreach (var (friend, player) in ent.Comp.Friends)
            {
                if (!IsDowned(friend) || _cloaks.IsCloaked(friend) || !_mind.TryGetMind(friend, out _, out var mind) || mind.UserId != player)
                    continue;

                var there = _transform.GetMapCoordinates(friend);
                var way = there.Position - here.Position;
                if (there.MapId != here.MapId || way.Length() > best)
                    continue;

                best = way.Length();
                offset = way;
                felt = friend;
            }
        }

        if (felt == null)
        {
            if (ent.Comp.Felt != null)
                _alerts.ClearAlert(ent, ent.Comp.Alert);

            ent.Comp.Felt = null;
            return;
        }

        var step = Math.Tau / Ways;
        var angle = new Angle(Math.Round(offset.ToWorldAngle().Theta / step) * step);
        if (angle != ent.Comp.Way)
        {
            ent.Comp.Way = angle;
            Dirty(ent);
        }

        if (ent.Comp.Felt == null)
            _alerts.ShowAlert(ent, ent.Comp.Alert);

        ent.Comp.Felt = felt;
    }
}
