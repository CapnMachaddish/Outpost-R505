using Robust.Shared.Serialization;

namespace Content.Shared._WG.Guidebook.Account;

/// <summary>
/// Server to client: the player's guidebook data, when it loads and again when the client's copy may be wrong, such
/// as after a change was dropped.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGGuideAccountStateEvent : EntityEventArgs
{
    public List<string> Favorites = new();

    public Dictionary<string, string> Read = new();

    /// <inheritdoc cref="WGGuideAccountData.Seeded"/>
    public bool Seeded;

    public bool LicenseAgreed;
}

/// <summary>Client to server: send my guidebook data.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideAccountRequestEvent : EntityEventArgs;

/// <summary>Client to server: add a page to my favourites or remove it.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideFavoriteEvent : EntityEventArgs
{
    public string Entry = string.Empty;

    public bool Add;
}

/// <summary>Client to server: put my favourites in this order.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideFavoriteOrderEvent : EntityEventArgs
{
    public List<string> Order = new();
}

/// <summary>Client to server: I read these pages at these text hashes.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReadEvent : EntityEventArgs
{
    /// <summary>Guide entry ID to the 16 hex digit hash of its text.</summary>
    public Dictionary<string, string> Pages = new();

    /// <summary>Whether this covers the whole book, as when a new account is seeded or the player marks all read.</summary>
    public bool All;
}
