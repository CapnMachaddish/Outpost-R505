using Content.Shared.Actions;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSkrell.Depth;

/// <summary>Opens the window with a Skrell's insights.</summary>
public sealed partial class WGSkrellDepthActionEvent : InstantActionEvent;

/// <summary>What the window shows: the insights so far, how many powers can be deepened now, and which.</summary>
[Serializable, NetSerializable]
public sealed class WGSkrellDepthEuiState(List<string> insights, int open, int untilNext, List<WGSkrellDepthOffer> offers) : EuiStateBase
{
    public readonly List<string> Insights = insights;
    public readonly int Open = open;
    public readonly int UntilNext = untilNext;
    public readonly List<WGSkrellDepthOffer> Offers = offers;
}

/// <summary>One way to deepen one power.</summary>
[Serializable, NetSerializable]
public sealed class WGSkrellDepthOffer(string id, string text)
{
    public readonly string Id = id;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class WGSkrellDeepenMessage(string id) : EuiMessageBase
{
    public readonly string Id = id;
}
