using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// One body in a player's library, offered to the character in <see cref="Slot"/> or, when null, to all; or a part
/// kept to add to bodies.
/// </summary>
[Serializable, NetSerializable]
public sealed class BodyRigEntry(int id, string name, string hash, int? slot = null, bool part = false, bool published = false)
{
    public readonly int Id = id;
    public readonly string Name = name;
    public readonly string Hash = hash;
    public readonly int? Slot = slot;
    public readonly bool Part = part;

    /// <summary>Whether every player on the server can open it.</summary>
    public readonly bool Published = published;

    /// <summary>Whether the character in a slot is offered this body. A character not saved yet gets the shared ones.</summary>
    public bool OfferedTo(int? slot)
    {
        return Slot == null || Slot == slot;
    }

    /// <summary>
    /// Whether the library lists it for the character in a slot: what that character is offered, and whatever is shared,
    /// which has to be reachable to stop sharing it or save over it.
    /// </summary>
    public bool ListedFor(int? slot)
    {
        return OfferedTo(slot) || Published;
    }
}

/// <summary>Client asks for its library.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigLibraryRequestEvent : EntityEventArgs;

/// <summary>Server sends a player's library.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigLibraryEvent(List<BodyRigEntry> entries, bool raised = false) : EntityEventArgs
{
    public readonly List<BodyRigEntry> Entries = entries;

    /// <summary>
    /// Whether this player's bodies may have more animation (<see cref="BodyRigCaps.Raised"/>). It only tells the studio:
    /// the server looks again at every save.
    /// </summary>
    public readonly bool Raised = raised;
}

/// <summary>
/// Client saves a body: a new entry with id 0, or a change to its entry. A null body renames the entry only. A new
/// entry belongs to the character in <see cref="Slot"/>, or to every character when null; a part has no slot.
/// </summary>
[Serializable, NetSerializable]
public sealed class BodyRigSaveEvent(int request, int id, string name, byte[]? body, int? slot = null, bool part = false) : EntityEventArgs
{
    /// <summary>Chosen by the client to match the result to the save.</summary>
    public readonly int Request = request;
    public readonly int Id = id;
    public readonly string Name = name;

    /// <summary>The body as <see cref="BodyRigForm.Packed"/>, so that the server knows its size before it reads it.</summary>
    public readonly byte[]? Body = body;
    public readonly int? Slot = slot;
    public readonly bool Part = part;
}

/// <summary>Client offers an entry to one character slot, or to every character with null.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigScopeEvent(int id, int? slot) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly int? Slot = slot;
}

/// <summary>Server answers a save: the entry as saved, or the Fluent id of why it wasn't.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigSaveResultEvent(int request, BodyRigEntry? entry, string? error, int size = 0) : EntityEventArgs
{
    public readonly int Request = request;
    public readonly BodyRigEntry? Entry = entry;
    public readonly string? Error = error;

    /// <summary>The encoded size in bytes of a body refused as too large; 0 otherwise.</summary>
    public readonly int Size = size;
}

/// <summary>Client deletes an entry. Saved characters keep wearing the body.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigDeleteEvent(int id) : EntityEventArgs
{
    public readonly int Id = id;
}

/// <summary>Client shares an entry with every player on the server, or stops sharing it.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigPublishEvent(int id, bool published) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly bool Published = published;
}

/// <summary>Client asks for a page of what players share: bodies or parts, newest first.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigSharedRequestEvent(bool part, string search, int page) : EntityEventArgs
{
    public readonly bool Part = part;

    /// <summary>Text the name or the author has to contain; empty for any.</summary>
    public readonly string Search = search;

    public readonly int Page = page;
}

/// <summary>A body or part a player shares.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigShared(string name, string author, string hash)
{
    public readonly string Name = name;
    public readonly string Author = author;
    public readonly string Hash = hash;
}

/// <summary>Server sends a page of what players share, as it was asked for.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigSharedEvent(bool part, string search, int page, List<BodyRigShared> entries, bool more) : EntityEventArgs
{
    public readonly bool Part = part;
    public readonly string Search = search;
    public readonly int Page = page;
    public readonly List<BodyRigShared> Entries = entries;

    /// <summary>Whether there is another page after this one.</summary>
    public readonly bool More = more;
}

/// <summary>Client asks for bodies by hash.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigArtRequestEvent(List<string> hashes) : EntityEventArgs
{
    public readonly List<string> Hashes = hashes;
}

/// <summary>
/// A body, as <see cref="BodyRigCodec"/> encodes it with PNG sheets; null when the server has none to show, which
/// is also sent unasked when an admin blocks one.
/// </summary>
[Serializable, NetSerializable]
public sealed class BodyRigArtEvent(string hash, byte[]? data, bool changed = false) : EntityEventArgs
{
    public readonly string Hash = hash;
    public readonly byte[]? Data = data;

    /// <summary>Sent unasked when there may be a body now where there was none: who wants it asks again.</summary>
    public readonly bool Changed = changed;
}
