using System.Numerics;
using Content.Shared._WG.Headshot;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Headshot;

/// <summary>A headshot thumbnail that smoothly grows to full size while hovered.</summary>
public sealed class HeadshotPortrait : TextureRect
{
    private readonly HeadshotZoom _zoom;
    private bool _hovered;

    public HeadshotPortrait()
    {
        _zoom = new HeadshotZoom(this);
        SetSize = new Vector2(HeadshotRules.ThumbnailSize, HeadshotRules.ThumbnailSize);
        Stretch = StretchMode.KeepAspectCentered;
        MouseFilter = MouseFilterMode.Pass;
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

    // Closing the examine tooltip only hides it, which also stops our frame updates.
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

        // The texture may be swapped or disposed under us, so it is handed over each frame.
        _zoom.Update(args.DeltaSeconds, _hovered, Texture);
    }
}
