using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSkrell.Chronicle;

[Serializable, NetSerializable]
public enum WGChronicleUiKey : byte
{
    Key,
}

/// <summary>One page as readers see it.</summary>
[Serializable, NetSerializable]
public sealed class WGChroniclePage(int id, int round, DateTime time, string text, List<string> signatures)
{
    public readonly int Id = id;
    public readonly int Round = round;
    public readonly DateTime Time = time;
    public readonly string Text = text;

    /// <summary>The names people signed with, as others saw them then.</summary>
    public readonly List<string> Signatures = signatures;
}

/// <summary>
/// What the open book shows, newest page first. It says nothing about whose book it is. It is a message to those who have
/// the book open: an interface state would go to everyone near it.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGChroniclePagesMessage(List<WGChroniclePage> pages, bool blank, bool written, bool saving, bool refused) : BoundUserInterfaceMessage
{
    public readonly List<WGChroniclePage> Pages = pages;

    /// <summary>Whether the book belongs to nobody any more.</summary>
    public readonly bool Blank = blank;

    /// <summary>Whether this round's page is written.</summary>
    public readonly bool Written = written;

    /// <summary>Whether something is on its way to the database.</summary>
    public readonly bool Saving = saving;

    /// <summary>Whether the keeper's last text was turned away because another page was stored already.</summary>
    public readonly bool Refused = refused;
}

/// <summary>Asks for the pages once the window is there to show them.</summary>
[Serializable, NetSerializable]
public sealed class WGChronicleReadyMessage : BoundUserInterfaceMessage;

/// <summary>Writes this round's page.</summary>
[Serializable, NetSerializable]
public sealed class WGChronicleWriteMessage(string text) : BoundUserInterfaceMessage
{
    public readonly string Text = text;
}

/// <summary>Reads one page aloud.</summary>
[Serializable, NetSerializable]
public sealed class WGChronicleReadMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}
