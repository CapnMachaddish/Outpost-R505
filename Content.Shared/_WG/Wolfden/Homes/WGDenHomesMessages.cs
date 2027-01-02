using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Homes;

/// <summary>Somebody in a list of a home: who lives there, who has asked, who was invited.</summary>
[Serializable, NetSerializable]
public readonly record struct WGDenPerson(Guid User, string Name, WGDenRank Rank);

/// <summary>A home as somebody sees it. Lists and the code are empty for those they don't concern.</summary>
[Serializable, NetSerializable]
public sealed class WGDenHomeEntry
{
    public Guid Id;
    public string Name = "";
    public string Owner = "";
    public bool Shared;
    public WGDenDoor Door;
    public string Code = "";

    /// <summary>Whether the edge of the hub leads there.</summary>
    public bool Head;

    public bool IsOwner;
    public bool IsKeeper;
    public bool LivesIn;
    public bool MayEnter;
    public bool HasAsked;
    public int People;
    public List<WGDenPerson> Members = new();
    public List<WGDenPerson> Asked = new();
    public List<WGDenPerson> Invited = new();
}

/// <summary>The homes that concern somebody, and those they could visit or ask at.</summary>
[Serializable, NetSerializable]
public sealed class WGDenHomesEuiState(List<WGDenHomeEntry> homes, bool mayFound) : EuiStateBase
{
    public readonly List<WGDenHomeEntry> Homes = homes;

    /// <summary>Whether they can found a home to share. Everybody lives in one at most.</summary>
    public readonly bool MayFound = mayFound;
}

[Serializable, NetSerializable]
public sealed class WGDenHomesMessage(WGDenHomeAction action, Guid home, Guid user = default, string text = "", byte number = 0) : EuiMessageBase
{
    public readonly WGDenHomeAction Action = action;
    public readonly Guid Home = home;
    public readonly Guid User = user;
    public readonly string Text = text;
    public readonly byte Number = number;
}

/// <summary>Whether what somebody wanted was done. There is one for each wish, in the same order.</summary>
[Serializable, NetSerializable]
public sealed class WGDenHomesAnswer(bool done) : EuiMessageBase
{
    public readonly bool Done = done;
}
