using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Crossing;

/// <summary>What a player is asked at an arch that leads to the other server.</summary>
[Serializable, NetSerializable]
public sealed class WGCrossingAskEuiState(string title, string text, string leave) : EuiStateBase
{
    public readonly string Title = title;
    public readonly string Text = text;

    /// <summary>What the button says that takes them there.</summary>
    public readonly string Leave = leave;
}

/// <summary>Their answer.</summary>
[Serializable, NetSerializable]
public sealed class WGCrossingAskMessage(bool leave) : EuiMessageBase
{
    public readonly bool Leave = leave;
}
