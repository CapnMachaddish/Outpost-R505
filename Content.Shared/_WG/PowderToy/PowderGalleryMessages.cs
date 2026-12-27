using Robust.Shared.Serialization;

namespace Content.Shared._WG.PowderToy;

/// <summary>Which creations the gallery lists, and in what order.</summary>
[Serializable, NetSerializable]
public enum PowderGallerySort : byte
{
    /// <summary>Most +1s first.</summary>
    Top,
    Newest,

    /// <summary>Only the player's own, newest first.</summary>
    Yours,
}

[Serializable, NetSerializable]
public enum PowderShareResult : byte
{
    Shared,
    NoTitle,
    Invalid,

    /// <summary>The same creation is already in the gallery.</summary>
    Known,

    /// <summary>A moderator removed this creation before.</summary>
    Removed,
    DailyLimit,
    TooMany,
    Unavailable,
}

/// <summary>A creation as the gallery lists it.</summary>
[Serializable, NetSerializable]
public sealed record PowderGalleryEntry(
    int Id,
    string Title,
    string Description,
    string Author,
    int Particles,
    DateTime CreatedAt,
    int Likes,
    bool Liked,
    bool Mine);

/// <summary>Client to server: send a page of the gallery. The number comes back with the answer.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryRequestEvent(int request, PowderGallerySort sort, string search, int page) : EntityEventArgs
{
    public readonly int Request = request;
    public readonly PowderGallerySort Sort = sort;
    public readonly string Search = search;
    public readonly int Page = page;
}

/// <summary>Server to client: a page of the gallery.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryPageEvent(
    int request,
    List<PowderGalleryEntry> entries,
    int page,
    int pages,
    int total,
    bool available) : EntityEventArgs
{
    public readonly int Request = request;
    public readonly List<PowderGalleryEntry> Entries = entries;
    public readonly int Page = page;
    public readonly int Pages = pages;
    public readonly int Total = total;

    /// <summary>Whether the gallery is switched on and loaded.</summary>
    public readonly bool Available = available;
}

/// <summary>Client to server: send these creations' thumbnails.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryThumbnailRequestEvent(List<int> ids) : EntityEventArgs
{
    public readonly List<int> Ids = ids;
}

/// <summary>Server to client: a thumbnail as <see cref="PowderGalleryRules.PackThumbnail"/> makes it.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryThumbnailEvent(int id, byte[] thumbnail) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly byte[] Thumbnail = thumbnail;
}

/// <summary>Client to server: open a creation.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryOpenEvent(int id) : EntityEventArgs
{
    public readonly int Id = id;
}

/// <summary>Server to client: a creation's save, or null if it can't be opened.</summary>
[Serializable, NetSerializable]
public sealed class PowderGallerySaveEvent(int id, string title, byte[]? save) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly string Title = title;
    public readonly byte[]? Save = save;
}

/// <summary>Client to server: share a creation.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryShareEvent(string title, string description, int particles, byte[] save, byte[] thumbnail)
    : EntityEventArgs
{
    public readonly string Title = title;
    public readonly string Description = description;
    public readonly int Particles = particles;
    public readonly byte[] Save = save;
    public readonly byte[] Thumbnail = thumbnail;
}

[Serializable, NetSerializable]
public sealed class PowderGalleryShareResultEvent(PowderShareResult result) : EntityEventArgs
{
    public readonly PowderShareResult Result = result;
}

/// <summary>Client to server: give a creation a +1, or take it back.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryLikeEvent(int id, bool liked) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly bool Liked = liked;
}

/// <summary>Server to client: how many +1s a creation has, and whether one of them is the player's.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryLikedEvent(int id, int likes, bool liked) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly int Likes = likes;
    public readonly bool Liked = liked;
}

/// <summary>Client to server: take a creation out of the gallery, as its author or a moderator.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryRemoveEvent(int id) : EntityEventArgs
{
    public readonly int Id = id;
}

/// <summary>Server to client: a creation is gone from the gallery.</summary>
[Serializable, NetSerializable]
public sealed class PowderGalleryRemovedEvent(int id) : EntityEventArgs
{
    public readonly int Id = id;
}
