using System.Numerics;
using Content.Client._WG.Headshot;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.ChatPortraits;

/// <summary>
/// A headshot in a chat line, in a square as tall as the log's text. The square is there before the picture is, so the
/// line doesn't move when it arrives. It looks the picture up as it draws, so one that is gone is never drawn. Hovering it
/// opens the full picture beside it.
/// </summary>
public sealed class WGChatPortrait : Control
{
    private readonly WGChatPortraitSystem _portraits;
    private readonly string _hash;
    private readonly Color _tint;
    private readonly HeadshotZoom _zoom;
    private bool _hovered;

    public WGChatPortrait(WGChatPortraitSystem portraits, string hash, Color tint)
    {
        _portraits = portraits;
        _hash = hash;
        _tint = tint;
        _zoom = new HeadshotZoom(this, beside: true);
        // Hovered, but clicks and the wheel still reach the log.
        MouseFilter = MouseFilterMode.Pass;
        Margin = new Thickness(0, 0, 4, 0);
        // The log hides a line's controls while it is scrolled out of view, and may measure them then.
        ReservesSpace = true;
    }

    /// <summary>The engine adds nothing to a line's height for a taller control, so this stays within one line of text.</summary>
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var font = Parent != null && Parent.TryGetStyleProperty<Font>("font", out var styled)
            ? styled
            : UserInterfaceManager.ThemeDefaults.DefaultFont;
        return new Vector2(font.GetLineHeight(UIScale) / UIScale);
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        _hovered = true;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hovered = false;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _hovered = false;
        _zoom.Close();
    }

    // The log hides a line's controls once it scrolls out of view.
    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (newVisible)
            return;

        _hovered = false;
        _zoom.Close();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_hovered && !_zoom.IsOpen)
            return;

        // The log can scroll the line out from under a mouse that stays still.
        var under = _hovered && GlobalRect.Contains(UserInterfaceManager.MousePositionScaled.Position);
        _zoom.Update(args.DeltaSeconds, under, _portraits.GetFull(_hash));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_portraits.Get(_hash) is not { } texture)
            return;

        var size = texture.Size * MathF.Min(PixelWidth / (float) texture.Width, PixelHeight / (float) texture.Height);
        handle.DrawTextureRect(texture, UIBox2.FromDimensions((PixelSize - size) / 2, size), _tint);
    }
}
