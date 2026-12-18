using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.TitleScreen;

/// <summary>Draws the title's letters over the whole lobby while they move, so the menu's edges don't cut them off.</summary>
public sealed class WGWordmarkOverlay : Control
{
    /// <summary>The title whose letters these are.</summary>
    public WGTitleWordmark? Wordmark { get; set; }

    /// <summary>An overlay that never takes the pointer.</summary>
    public WGWordmarkOverlay()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (Wordmark is { Lifted: true, VisibleInTree: true } wordmark)
            wordmark.DrawLetters(handle, (Vector2) (wordmark.GlobalPixelPosition - GlobalPixelPosition));
    }
}
