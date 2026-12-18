using Robust.Shared.Serialization;

namespace Content.Shared._WG.Numob;

/// <summary>Client asks the server to start or stop sending numob debug text.</summary>
[Serializable, NetSerializable]
public sealed class RequestNumobDebugMessage : EntityEventArgs
{
    /// <summary>Whether the client wants the text.</summary>
    public bool Enabled;

    /// <summary>The mob under the client's cursor, the only one whose whole text is sent.</summary>
    public NetEntity? Detail;
}

/// <summary>Server sends the debug text for each mob near the client.</summary>
[Serializable, NetSerializable]
public sealed class NumobDebugMessage : EntityEventArgs
{
    /// <summary>Short debug text per mob, shown above every mob.</summary>
    public Dictionary<NetEntity, string> Text = new();

    /// <summary>The rest of the debug text, for the mob under the cursor only.</summary>
    public Dictionary<NetEntity, string> Detail = new();
}
