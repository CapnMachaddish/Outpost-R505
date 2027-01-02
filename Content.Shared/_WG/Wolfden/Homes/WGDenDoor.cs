using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Homes;

/// <summary>Who may come into a home beside those who live there. Added to at the end only, as it is saved by number.</summary>
[Serializable, NetSerializable]
public enum WGDenDoor : byte
{
    /// <summary>Nobody.</summary>
    Closed,

    /// <summary>Whoever was invited.</summary>
    Invite,

    /// <summary>Whoever has the code. It makes them one of those who live there.</summary>
    Code,

    /// <summary>Anybody can ask to live there.</summary>
    Requests,

    /// <summary>Anybody may visit, and ask to live there.</summary>
    Public,
}

/// <summary>What somebody may do in a home. Added to at the end only, as it is saved by number.</summary>
[Serializable, NetSerializable]
public enum WGDenRank : byte
{
    /// <summary>Lives there.</summary>
    Member,

    /// <summary>Lets people in and sends them away.</summary>
    Keeper,
}

/// <summary>What somebody does about a home.</summary>
[Serializable, NetSerializable]
public enum WGDenHomeAction : byte
{
    /// <summary>Makes it the one the edge of the hub leads to.</summary>
    Head,

    /// <summary>Founds a home to share. The text is its name.</summary>
    Found,

    /// <summary>The text is the new name.</summary>
    Rename,

    /// <summary>The number is a <see cref="WGDenDoor"/>.</summary>
    Door,
    NewCode,

    /// <summary>The text is the code of a home.</summary>
    JoinByCode,
    Ask,

    /// <summary>The user is somebody who has asked.</summary>
    Accept,
    Refuse,

    /// <summary>The text is the name of a player who is here.</summary>
    Invite,

    /// <summary>The user is one of those who live there, or who were invited.</summary>
    Remove,

    /// <summary>The number is a <see cref="WGDenRank"/>.</summary>
    Rank,
    HandOver,
    Leave,
}
