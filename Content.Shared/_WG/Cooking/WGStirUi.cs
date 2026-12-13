using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cooking;

/// <summary>The stirring minigame, played in the hearth window, is done: <see cref="Score"/> from 0 (sloppy) to 1 (three smooth turns in the ring).</summary>
[Serializable, NetSerializable]
public sealed class WGStirMessage(float score) : BoundUserInterfaceMessage
{
    public readonly float Score = score;
}
