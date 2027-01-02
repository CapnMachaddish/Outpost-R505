using System.Linq;
using Content.Server._WG.Shards;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>What staff do with homes, whoever they belong to.</summary>
public sealed partial class WGDenHomeSystem
{
    /// <summary>What staff call a zone: a home by its name or its owner, and any other by its kind.</summary>
    public string NameOf(WGShard shard)
    {
        if (shard.Map is { } map && map == _den.HubMap)
            return Loc.GetString("wg-den-board-hub");
        if (TryGetHome(shard, out var home))
            return home.Shared ? home.Name : Loc.GetString("wg-den-homes-of", ("owner", home.OwnerName));

        return Loc.GetString("wg-den-board-zone", ("kind", shard.Kind.Id), ("id", $"{shard.Id}"[..8]));
    }

    /// <summary>
    /// Takes somebody to the home they have in mind. False if it isn't ready: it is woken then, or they are asked about the new
    /// land that is due, as at the edge of the hub.
    /// </summary>
    public bool BringHome(EntityUid who, NetUserId user)
    {
        if (HeadOf(user) is not { } home)
            return false;
        if (home is { State: WGShardState.Stored, Fault: null })
            _shards.Wake(home);
        if (_players.TryGetSessionById(user, out var player) && MakeAnewIfDue(home, player))
            return false;

        return Bring(who, home, map => new EntityCoordinates(map, Arrival));
    }

    /// <summary>Takes somebody to the road around the stone, also from elsewhere in the hub.</summary>
    public bool BringToHub(EntityUid who)
    {
        return _den.HubMap is { } hub && _shards.TryGetShard(hub, out var shard) && Bring(who, shard, map => _den.ArrivalIn(map));
    }

    /// <summary>Takes somebody to where somebody else stands. Beside them, and not into the chair or the locker they are in.</summary>
    public bool BringTo(EntityUid who, EntityUid other)
    {
        return Transform(other).MapUid is { } there && _shards.TryGetShard(there, out var shard) && Bring(who, shard, map => new EntityCoordinates(map, _transform.GetWorldPosition(other)));
    }

    private bool Bring(EntityUid who, WGShard shard, Func<EntityUid, EntityCoordinates?> place)
    {
        if (shard.Map is not { } map || !_shards.IsOpen(shard) || place(map) is not { } at)
            return false;
        if (Transform(who).MapUid != map)
            return _shards.Cross(who, shard, at);

        _shards.Move(who, map, at);
        return true;
    }

    /// <summary>
    /// Gives a home to somebody who lives there or is on the server. False if there is nobody by that name, or they have one
    /// like it already.
    /// </summary>
    public bool GiveAway(WGShard shard, string name)
    {
        if (!TryGetHome(shard, out var home))
            return false;

        Guid next;
        var member = home.Members.FirstOrDefault(one => string.Equals(one.Value.Name, name, StringComparison.OrdinalIgnoreCase));
        if (member.Value != null)
            (next, name) = (member.Key, member.Value.Name);
        else if (_players.TryGetSessionByUsername(name, out var player))
            (next, name) = (player.UserId.UserId, player.Name);
        else
            return false;

        if (next == home.Owner || (home.Shared ? SharedHomeOf(new NetUserId(next)) is { } other && other != shard : HomeOf(new NetUserId(next)) != null))
            return false;

        var members = new Dictionary<Guid, WGDenMember>(home.Members);
        members.Remove(next);
        Note(shard, home with { Owner = next, OwnerName = name, Members = members });
        return true;
    }

    /// <summary>Has the land around a home made anew the next time somebody comes home.</summary>
    public bool DueNow(WGShard shard)
    {
        if (!TryGetHome(shard, out var home) || _cfg.GetCVar(Content.Shared._WG.Wolfden.WGDenCVars.ResetHours) <= 0)
            return false;

        Note(shard, home with { Due = DateTime.UtcNow });
        return true;
    }

    /// <summary>Deletes a home for good. False while anybody is in it, asleep or not.</summary>
    public bool Remove(WGShard shard)
    {
        if (!TryGetHome(shard, out _) || _shards.CountPeople(shard) > 0 || shard.Map is { } map && _shards.PeopleIn(map).Count > 0)
            return false;

        _shards.Delete(shard);
        return true;
    }

    private void Note(WGShard shard, WGDenHome home)
    {
        _shards.SetNote(shard, home.Write());
        foreach (var eui in _open)
        {
            eui.StateDirty();
        }
    }
}
