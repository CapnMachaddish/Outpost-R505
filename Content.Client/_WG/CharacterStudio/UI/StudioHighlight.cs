using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>A frame around another control that fades after a moment, over whatever window or menu it is in.</summary>
public sealed class StudioHighlight : Control
{
    private const float Seconds = 2;

    /// <summary>For how much of that it is as bright as it gets.</summary>
    private const float Steady = 1.2f;

    private const float Room = 3;

    private static readonly Color Colour = Color.FromHex("#FFC53D");

    private readonly Control _around;
    private float _shown;

    public StudioHighlight(Control around)
    {
        _around = around;
        MouseFilter = MouseFilterMode.Ignore;
        Follow();
    }

    /// <summary>The control it points at.</summary>
    public Control Around => _around;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _shown += args.DeltaSeconds;
        if (_shown > Seconds || !_around.VisibleInTree)
        {
            // Its parent is going through its children now.
            Visible = false;
            UserInterfaceManager.DeferAction(Orphan);
            return;
        }

        Follow();
    }

    /// <summary>Lies over the control, as far as that isn't scrolled out of sight.</summary>
    private void Follow()
    {
        var from = _around.GlobalPosition;
        var to = from + _around.Size;
        for (var at = _around.Parent; at != null; at = at.Parent)
        {
            if (at is not ScrollContainer)
                continue;

            from = Vector2.Max(from, at.GlobalPosition);
            to = Vector2.Min(to, at.GlobalPosition + at.Size);
        }

        var size = Vector2.Max(Vector2.Zero, to - from) + new Vector2(Room, Room) * 2;
        if (SetSize != size)
            SetSize = size;

        LayoutContainer.SetPosition(this, from - new Vector2(Room, Room));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var alpha = _shown < Steady ? 1 : MathF.Max(0, 1 - (_shown - Steady) / (Seconds - Steady));
        var box = PixelSizeBox;
        var line = MathF.Max(2, MathF.Round(2 * UIScale));
        var colour = Colour.WithAlpha(alpha);
        handle.DrawRect(box, Colour.WithAlpha(alpha * 0.12f));
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Right, box.Top + line), colour);
        handle.DrawRect(new UIBox2(box.Left, box.Bottom - line, box.Right, box.Bottom), colour);
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Left + line, box.Bottom), colour);
        handle.DrawRect(new UIBox2(box.Right - line, box.Top, box.Right, box.Bottom), colour);
    }
}