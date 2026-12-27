using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cyborgs;

/// <summary>What becomes of an AI's player who leaves the core.</summary>
[Serializable, NetSerializable]
public sealed class WGAiLeaveEuiState(string text, int revision) : EuiStateBase
{
    public readonly string Text = text;

    /// <summary>Goes up each time the text changes, and comes back with the answer.</summary>
    public readonly int Revision = revision;
}

/// <summary>The AI's player confirms that they leave, after reading the text of this revision.</summary>
[Serializable, NetSerializable]
public sealed class WGAiLeaveMessage(int revision) : EuiMessageBase
{
    public readonly int Revision = revision;
}
