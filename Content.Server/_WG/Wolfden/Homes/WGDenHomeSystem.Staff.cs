using System.Linq;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden.Events;
using Content.Shared._WG.Wolfden.Homes;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>What staff do with homes, whoever they belong to.</summary>
public sealed partial class WGDenHomeSystem
{
    /// <summary>What staff call a zone: a home by its name or its owner, and any other by its kind.</summary>
    public string NameOf(WGShard shard)
    {
        if (shard == _den.HubZone)
            return Loc.GetString("wg-den-board-hub");
        if (shard.Kind == WGDenSystem.HubKind)
            return Loc.GetString(shard == _den.NextHubZone ? "wg-den-zone-next-hub" : "wg-den-zone-old-hub");
        if (TryGetHome(shard, out var home))
            return home.Shared ? home.Name : Loc.GetString("wg-den-homes-of", ("owner", OwnerOf(home)));

        return Loc.GetString("wg-den-board-zone", ("kind", KindOf(shard)), ("id", $"{shard.Id}"[..8]));
    }

    /// <summary>What a kind of zone is called, or its ID if it has no name.</summary>
    public string KindOf(WGShard shard)
    {
        return Loc.TryGetString($"wg-den-kind-{shard.Kind.Id.ToLowerInvariant()}", out var name) ? name : shard.Kind.Id;
    }

    /// <summary>Where something that is planned will happen.</summary>
    public string PlaceOf(WGDenPlannedEvent planned)
    {
        return planned.InHub ? Loc.GetString("wg-den-board-hub") : planned.Shard is { } shard ? NameOf(shard) : Loc.GetString("wg-den-board-everywhere");
    }

    /// <summary>Changes something about a home the way its owner could. False if that can't be done.</summary>
    public bool ChangeForOwner(WGShard shard, WGDenHomesMessage wish)
    {
        if (!_shards.Listed || !TryGetHome(shard, out var home) || Change(home, new NetUserId(home.Owner), wish) is not { } changed)
            return false;

        Note(shard, changed);
        return true;
    }

    /// <summary>
    /// Takes everybody out of a zone to the hub, those who sleep there as well. Gives how many went and how many could not, which is
    /// everybody while one of the two zones is being saved.
    /// </summary>
    public (int Out, int Left) BringAllToHub(WGShard shard)
    {
        if (shard.Map is not { } map || shard == _den.HubZone)
            return default;

        // Whoever is carried goes with the one who carries them, and counts as well.
        var people = _shards.BodiesIn(map).ToList();
        foreach (var who in _shards.PeopleIn(map))
        {
            // Somebody who was pulled along is out already.
            if (Transform(who).MapUid == map)
                BringToHub(who);
        }

        var left = people.Count(who => Transform(who).MapUid == map);
        return (people.Count - left, left);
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

    /// <summary>Whether the land around homes is made anew at all.</summary>
    public bool LandRenews => _cfg.GetCVar(Content.Shared._WG.Wolfden.WGDenCVars.ResetHours) > 0;

    /// <summary>Has the land around a home made anew the next time somebody comes home.</summary>
    public bool DueNow(WGShard shard)
    {
        if (!TryGetHome(shard, out var home) || !LandRenews)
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
