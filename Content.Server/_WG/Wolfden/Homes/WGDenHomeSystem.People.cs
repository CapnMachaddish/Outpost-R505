using System.Linq;
using Content.Server._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>Homes that several share: who lives there, who may come in, and which one somebody is led to.</summary>
public sealed partial class WGDenHomeSystem
{
    /// <summary>Letters of a code. None looks like another.</summary>
    private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 6;

    /// <summary>Most homes of others that are listed.</summary>
    private const int MostListed = 60;

    [Dependency] private IPlayerManager _players = default!;

    /// <summary>The home each player has in mind, until the server stops.</summary>
    private readonly Dictionary<NetUserId, Guid> _heads = new();
    private readonly List<WGDenHomesEui> _open = new();

    private void InitializePeople()
    {
        SubscribeLocalEvent<WGDenStoneComponent, GetVerbsEvent<ActivationVerb>>(OnStoneVerbs);
    }

    private void OnStoneVerbs(Entity<WGDenStoneComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!_enabled || !args.CanAccess || !args.CanInteract || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        var player = actor.PlayerSession;
        args.Verbs.Add(new ActivationVerb { Text = Loc.GetString("wg-den-homes-verb"), Act = () => Open(player) });
    }

    public void Open(ICommonSession player)
    {
        if (_open.Exists(eui => eui.Player == player))
            return;

        var window = new WGDenHomesEui(this);
        _open.Add(window);
        _euis.OpenEui(window, player);
    }

    internal void Forget(WGDenHomesEui eui) => _open.Remove(eui);

    /// <summary>Every home there is, awake or on disk.</summary>
    public IEnumerable<(WGShard Shard, WGDenHome Home)> All()
    {
        foreach (var shard in _shards.Shards)
        {
            if (shard.Goal != WGShardGoal.Gone && TryGetHome(shard, out var home))
                yield return (shard, home);
        }
    }

    /// <summary>The home somebody shares with others, or null.</summary>
    public WGShard? SharedHomeOf(NetUserId user) => All().FirstOrDefault(one => one.Home.Shared && WGDenHomeRules.LivesIn(one.Home, user)).Shard;

    /// <summary>Where the edge of the hub leads somebody: to the home they have in mind, or else to their own.</summary>
    public WGShard? HeadOf(NetUserId user) => PickedBy(user) ?? HomeOf(user);

    /// <summary>The home somebody has picked for the edge to lead to, or null if they have picked none that they may enter.</summary>
    public WGShard? PickedBy(NetUserId user)
    {
        return _heads.TryGetValue(user, out var id) && _shards.TryGetShard(id, out var wanted) && wanted.Goal != WGShardGoal.Gone && MayEnter(wanted, user) ? wanted : null;
    }

    /// <summary>Whether a zone is a home that somebody may come into.</summary>
    public bool MayEnter(WGShard shard, NetUserId user) => TryGetHome(shard, out var home) && WGDenHomeRules.MayEnter(home, user);

    /// <summary>The name of an owner. Homes from before names were noted have it once their owner has been there again.</summary>
    public string OwnerOf(WGDenHome home)
    {
        if (home.OwnerName.Length > 0)
            return home.OwnerName;

        return _players.TryGetSessionById(new NetUserId(home.Owner), out var owner) ? owner.Name : Loc.GetString("wg-den-homes-somebody");
    }

    /// <summary>What somebody sees of the homes there are.</summary>
    public WGDenHomesEuiState Seen(NetUserId user)
    {
        var head = HeadOf(user)?.Id;
        var entries = new List<WGDenHomeEntry>();
        foreach (var (shard, home) in All())
        {
            var lives = WGDenHomeRules.LivesIn(home, user);
            var keeps = WGDenHomeRules.Keeps(home, user);
            if (!lives && !WGDenHomeRules.MayEnter(home, user) && !(home.Shared && home.Door == WGDenDoor.Requests))
                continue;

            entries.Add(new WGDenHomeEntry
            {
                Id = shard.Id,
                Name = home.Name,
                Owner = OwnerOf(home),
                Shared = home.Shared,
                Door = home.Door,
                Code = keeps ? home.Code : "",
                Head = shard.Id == head,
                IsOwner = home.Owner == user.UserId,
                IsKeeper = keeps,
                LivesIn = lives,
                MayEnter = WGDenHomeRules.MayEnter(home, user),
                HasAsked = home.Asked.ContainsKey(user),
                People = home.Members.Count + 1,
                Members = lives ? home.Members.Select(one => new WGDenPerson(one.Key, one.Value.Name, one.Value.Rank)).OrderBy(one => one.Name, StringComparer.Ordinal).ToList() : new(),
                Asked = keeps ? People(home.Asked) : new(),
                Invited = keeps ? People(home.Invited) : new(),
            });
        }

        // One's own first, and then the fullest.
        entries = entries.OrderByDescending(one => one.LivesIn).ThenBy(one => one.Shared).ThenByDescending(one => one.People).ThenBy(one => one.Id).Take(MostListed).ToList();
        return new WGDenHomesEuiState(entries, SharedHomeOf(user) == null);

        static List<WGDenPerson> People(Dictionary<Guid, string> all) => all.Select(one => new WGDenPerson(one.Key, one.Value, WGDenRank.Member)).OrderBy(one => one.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>Does what somebody wants done about a home, if it is theirs to do.</summary>
    public bool Act(ICommonSession player, WGDenHomesMessage wish)
    {
        if (!_enabled || !_shards.Listed || player.Status is SessionStatus.Disconnected)
            return false;

        var done = Do(player, wish);
        ShowAnew();
        return done;
    }

    /// <summary>Has every open window show the homes as they are now.</summary>
    private void ShowAnew()
    {
        foreach (var eui in _open)
        {
            eui.StateDirty();
        }
    }

    private bool Do(ICommonSession player, WGDenHomesMessage wish)
    {
        var user = player.UserId;
        switch (wish.Action)
        {
            case WGDenHomeAction.Found:
                var name = WGDenHomeRules.Clean(wish.Text);
                return name.Length > 0 && SharedHomeOf(user) == null && Settle(user, shared: name) != null;
            case WGDenHomeAction.JoinByCode:
                if (SharedHomeOf(user) != null)
                    return false;

                foreach (var (there, home) in All().Where(one => WGDenHomeRules.Opens(one.Home, wish.Text)).ToList())
                {
                    if (WGDenHomeRules.Join(home, user, player.Name, wish.Text) is not { } joined)
                        continue;

                    _shards.SetNote(there, joined.Write());
                    return true;
                }

                return false;
        }

        if (!_shards.TryGetShard(wish.Home, out var shard) || !TryGetHome(shard, out var old))
            return false;

        if (wish.Action == WGDenHomeAction.Head)
        {
            if (!WGDenHomeRules.MayEnter(old, user))
                return false;

            _heads[user] = shard.Id;
            return true;
        }

        var changed = wish.Action switch
        {
            WGDenHomeAction.Ask when SharedHomeOf(user) == null => WGDenHomeRules.Join(old, user, player.Name, null) ?? WGDenHomeRules.Ask(old, user, player.Name),
            WGDenHomeAction.Ask => null,
            WGDenHomeAction.Leave => WGDenHomeRules.Leave(old, user),
            _ => Change(old, user, wish),
        };
        if (changed == null)
            return false;

        _shards.SetNote(shard, changed.Write());
        return true;
    }

    /// <summary>What its owner, or a keeper of it, changes about a home. Null if it isn't theirs to change.</summary>
    private WGDenHome? Change(WGDenHome old, NetUserId user, WGDenHomesMessage wish)
    {
        return wish.Action switch
        {
            WGDenHomeAction.Rename => WGDenHomeRules.Rename(old, user, wish.Text),
            WGDenHomeAction.Door => WGDenHomeRules.SetDoor(old, user, (WGDenDoor) wish.Number, NewCode()),
            WGDenHomeAction.NewCode => old.Door == WGDenDoor.Code ? WGDenHomeRules.SetDoor(old, user, WGDenDoor.Code, NewCode()) : null,
            WGDenHomeAction.Accept when SharedHomeOf(new NetUserId(wish.User)) == null => WGDenHomeRules.Accept(old, user, wish.User),
            WGDenHomeAction.Refuse => WGDenHomeRules.Refuse(old, user, wish.User),
            WGDenHomeAction.Invite => _players.TryGetSessionByUsername(wish.Text.Trim(), out var guest) ? WGDenHomeRules.Invite(old, user, guest.UserId, guest.Name) : null,
            WGDenHomeAction.Remove => WGDenHomeRules.Remove(old, user, wish.User),
            WGDenHomeAction.Rank => WGDenHomeRules.SetRank(old, user, wish.User, (WGDenRank) wish.Number),
            WGDenHomeAction.HandOver => WGDenHomeRules.HandOver(old, user, wish.User),
            _ => null,
        };
    }

    private string NewCode() => string.Concat(Enumerable.Range(0, CodeLength).Select(_ => CodeLetters[_random.Next(CodeLetters.Length)]));
}
