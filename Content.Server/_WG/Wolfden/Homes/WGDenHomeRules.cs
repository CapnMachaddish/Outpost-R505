using System.Linq;
using Content.Shared._WG.Wolfden.Homes;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>
/// Who may come into a home and who may change what about it. Each change gives the home as it is then, or null if it isn't
/// theirs to make. Knows nothing of the server.
/// </summary>
public static class WGDenHomeRules
{
    /// <summary>How many can live in a home, the owner included, and how many can wait to be let in.</summary>
    public const int MostMembers = 12;
    public const int MostWaiting = 20;
    public const int LongestName = 32;

    public static bool LivesIn(WGDenHome home, Guid user) => home.Owner == user || home.Members.ContainsKey(user);

    public static bool MayEnter(WGDenHome home, Guid user) => LivesIn(home, user) || home.Door switch
    {
        WGDenDoor.Public => true,
        WGDenDoor.Closed => false,
        _ => home.Invited.ContainsKey(user),
    };

    /// <summary>Whether somebody lets people in and sends them away.</summary>
    public static bool Keeps(WGDenHome home, Guid user) => home.Owner == user || home.Members.GetValueOrDefault(user)?.Rank == WGDenRank.Keeper;

    private static bool IsFull(WGDenHome home) => home.Members.Count + 1 >= MostMembers;

    /// <summary>Changes only the owner makes.</summary>
    public static WGDenHome? Rename(WGDenHome home, Guid user, string name)
    {
        name = Clean(name);
        return home.Owner == user && home.Shared && name.Length > 0 ? home with { Name = name } : null;
    }

    public static WGDenHome? SetDoor(WGDenHome home, Guid user, WGDenDoor door, string code)
    {
        if (home.Owner != user || !Enum.IsDefined(door))
            return null;

        // Nobody waits at a door that no longer takes requests, and an old code opens nothing.
        var asked = door is WGDenDoor.Requests or WGDenDoor.Public ? home.Asked : new Dictionary<Guid, string>();
        return home with { Door = door, Asked = asked, Code = door == WGDenDoor.Code ? code : "" };
    }

    public static WGDenHome? SetRank(WGDenHome home, Guid user, Guid member, WGDenRank rank)
    {
        return home.Owner == user && Enum.IsDefined(rank) && home.Members.TryGetValue(member, out var there)
            ? home with { Members = With(home.Members, member, there with { Rank = rank }) }
            : null;
    }

    /// <summary>The next owner has to live there. The last one stays as a keeper.</summary>
    public static WGDenHome? HandOver(WGDenHome home, Guid user, Guid next)
    {
        if (home.Owner != user || !home.Shared || !home.Members.TryGetValue(next, out var heir))
            return null;

        return home with { Owner = next, OwnerName = heir.Name, Members = With(Without(home.Members, next), user, new WGDenMember(home.OwnerName, WGDenRank.Keeper)) };
    }

    /// <summary>Changes a keeper makes as well.</summary>
    public static WGDenHome? Invite(WGDenHome home, Guid user, Guid guest, string name)
    {
        return Keeps(home, user) && home.Door != WGDenDoor.Closed && !LivesIn(home, guest) && home.Invited.Count < MostWaiting
            ? home with { Invited = With(home.Invited, guest, name), Asked = Without(home.Asked, guest) }
            : null;
    }

    public static WGDenHome? Accept(WGDenHome home, Guid user, Guid who)
    {
        return Keeps(home, user) && home.Shared && !IsFull(home) && home.Asked.TryGetValue(who, out var name)
            ? home with { Asked = Without(home.Asked, who), Invited = Without(home.Invited, who), Members = With(home.Members, who, new WGDenMember(name, WGDenRank.Member)) }
            : null;
    }

    public static WGDenHome? Refuse(WGDenHome home, Guid user, Guid who)
    {
        return Keeps(home, user) && home.Asked.ContainsKey(who) ? home with { Asked = Without(home.Asked, who) } : null;
    }

    /// <summary>Sends a member away or takes an invitation back. A keeper can't send another keeper away.</summary>
    public static WGDenHome? Remove(WGDenHome home, Guid user, Guid who)
    {
        if (!Keeps(home, user) || who == user)
            return null;
        if (home.Invited.ContainsKey(who))
            return home with { Invited = Without(home.Invited, who) };
        if (!home.Members.TryGetValue(who, out var member) || member.Rank == WGDenRank.Keeper && home.Owner != user)
            return null;

        return home with { Members = Without(home.Members, who) };
    }

    /// <summary>What somebody does for themselves.</summary>
    public static WGDenHome? Ask(WGDenHome home, Guid user, string name)
    {
        return home.Shared && home.Door is WGDenDoor.Requests or WGDenDoor.Public && !LivesIn(home, user) && home.Asked.Count < MostWaiting && !home.Asked.ContainsKey(user)
            ? home with { Asked = With(home.Asked, user, name) }
            : null;
    }

    /// <summary>Whether somebody typed the code of a home.</summary>
    public static bool Opens(WGDenHome home, string? code)
    {
        return home.Door == WGDenDoor.Code && home.Code.Length > 0 && string.Equals(code?.Trim(), home.Code, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>With the code, or after an invitation.</summary>
    public static WGDenHome? Join(WGDenHome home, Guid user, string name, string? code)
    {
        if (!home.Shared || LivesIn(home, user) || IsFull(home))
            return null;

        if (!Opens(home, code) && !(home.Door != WGDenDoor.Closed && home.Invited.ContainsKey(user)))
            return null;

        return home with
        {
            Members = With(home.Members, user, new WGDenMember(name, WGDenRank.Member)),
            Asked = Without(home.Asked, user),
            Invited = Without(home.Invited, user),
        };
    }

    /// <summary>The owner has to hand it over first.</summary>
    public static WGDenHome? Leave(WGDenHome home, Guid user)
    {
        return home.Members.ContainsKey(user) ? home with { Members = Without(home.Members, user) } : null;
    }

    public static string Clean(string name)
    {
        var plain = new string(name.Where(letter => !char.IsControl(letter) && letter is not ('[' or ']')).ToArray()).Trim();
        return plain.Length <= LongestName ? plain : plain[..LongestName].TrimEnd();
    }

    private static Dictionary<Guid, T> With<T>(Dictionary<Guid, T> all, Guid who, T what) => new(all) { [who] = what };

    private static Dictionary<Guid, T> Without<T>(Dictionary<Guid, T> all, Guid who)
    {
        var left = new Dictionary<Guid, T>(all);
        left.Remove(who);
        return left;
    }
}
