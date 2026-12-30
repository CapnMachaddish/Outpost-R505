using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.UserInterface.Controls;

/// <summary>A scroll box that measures its contents only at the width it is placed at.</summary>
public sealed class WGStableScrollContainer : ScrollContainer
{
    private bool _placing;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return _placing || ReturnMeasure ? base.MeasureOverride(availableSize) : Vector2.Zero;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _placing = true;
        try
        {
            return base.ArrangeOverride(finalSize);
        }
        finally
        {
            _placing = false;
        }
    }
}
