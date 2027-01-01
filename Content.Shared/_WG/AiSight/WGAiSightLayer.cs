using Content.Shared.Eye;

namespace Content.Shared._WG.AiSight;

/// <summary>The visibility layers that keep people an AI doesn't see from being sent to it.</summary>
public static class WGAiSightLayer
{
    /// <summary>No camera of their ship shows them.</summary>
    public const int Unseen = (int) VisibilityFlags.WGAiUnseen;

    /// <summary>They aren't beside a core whose AI has no eye and looks out of the core itself.</summary>
    public const int Far = (int) VisibilityFlags.WGAiFar;

    public const int All = Unseen | Far;

    /// <summary>An entity's visibility mask without these layers, for code that takes any unusual layer for a cloak or a ghost.</summary>
    public static int Without(int mask) => mask & ~All;
}
