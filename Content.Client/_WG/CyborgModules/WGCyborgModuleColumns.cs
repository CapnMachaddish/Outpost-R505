using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CyborgModules;

/// <summary>
/// Two columns: its second child gets a fixed width first and its first child the rest, so text that wraps can't push the
/// second off the edge.
/// </summary>
public sealed class WGCyborgModuleColumns : Container
{
    private const float SideWidth = 310;
    private const float Gap = 10;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (ChildCount != 2)
            return Vector2.Zero;

        var (main, side) = (GetChild(0), GetChild(1));
        side.Measure(new Vector2(SideWidth, availableSize.Y));
        main.Measure(new Vector2(Math.Max(availableSize.X - SideWidth - Gap, 0), availableSize.Y));
        return new Vector2(main.DesiredSize.X + Gap + SideWidth, Math.Max(main.DesiredSize.Y, side.DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (ChildCount != 2)
            return finalSize;

        var left = Math.Max(finalSize.X - SideWidth, 0);
        GetChild(0).Arrange(new UIBox2(0, 0, Math.Max(left - Gap, 0), finalSize.Y));
        GetChild(1).Arrange(new UIBox2(left, 0, left + SideWidth, finalSize.Y));
        return finalSize;
    }
}
