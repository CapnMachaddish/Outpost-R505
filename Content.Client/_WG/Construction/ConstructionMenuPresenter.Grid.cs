using Robust.Client.Graphics;

namespace Content.Client.Construction.UI;

internal sealed partial class ConstructionMenuPresenter
{
    /// <summary>The side of a grid view cell, in virtual pixels.</summary>
    private const float WgGridCell = 43f;

    /// <summary>How much the grid view enlarges an icon that fits its cell.</summary>
    private const float WgGridScale = 1.35f;

    /// <summary>The scale that draws an icon enlarged, but no larger than its cell.</summary>
    private static float WgGridIconScale(Texture icon)
    {
        return MathF.Min(WgGridScale, WgGridCell / MathF.Max(1, MathF.Max(icon.Width, icon.Height)));
    }
}
