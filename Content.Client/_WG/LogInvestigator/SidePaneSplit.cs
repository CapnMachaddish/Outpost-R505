using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.LogInvestigator;

/// <summary>
/// Two panes side by side with a draggable bar between them. The right pane keeps the width the bar sets,
/// so a wider window goes to the left pane.
/// </summary>
public sealed class SidePaneSplit : Container
{
    private const float BarWidth = 8;

    private readonly SplitBar _bar;
    private float _sideWidth = 400;

    /// <summary>The width the right pane asks for, in virtual pixels.</summary>
    public float SideWidth
    {
        get => _sideWidth;
        set
        {
            _sideWidth = value;
            InvalidateMeasure();
        }
    }

    /// <summary>The narrowest the left pane may be dragged.</summary>
    public float LeftMinWidth { get; set; } = 600;

    /// <summary>The narrowest the right pane may be dragged.</summary>
    public float SideMinWidth { get; set; } = 300;

    public SidePaneSplit()
    {
        _bar = new SplitBar(this);
        AddChild(_bar);
    }

    protected override void ChildAdded(Control newChild)
    {
        base.ChildAdded(newChild);
        _bar.SetPositionLast();
    }

    /// <summary>The right pane's width in a split of the given width.</summary>
    private float SideFor(float width)
    {
        var max = Math.Max(SideMinWidth, width - BarWidth - LeftMinWidth);
        return Math.Clamp(_sideWidth, SideMinWidth, max);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (ChildCount < 3)
            return Vector2.Zero;

        var left = GetChild(0);
        var right = GetChild(1);
        var side = SideFor(availableSize.X);

        right.Measure(availableSize with { X = side });
        left.Measure(availableSize with { X = Math.Max(0, availableSize.X - side - BarWidth) });
        _bar.Measure(availableSize with { X = BarWidth });

        return new Vector2(
            left.DesiredSize.X + BarWidth + right.DesiredSize.X,
            Math.Max(left.DesiredSize.Y, right.DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (ChildCount < 3)
            return finalSize;

        var side = SideFor(finalSize.X);
        var split = Math.Max(0, finalSize.X - side - BarWidth);

        GetChild(0).Arrange(new UIBox2(0, 0, split, finalSize.Y));
        _bar.Arrange(new UIBox2(split, 0, split + BarWidth, finalSize.Y));
        GetChild(1).Arrange(new UIBox2(split + BarWidth, 0, finalSize.X, finalSize.Y));
        return finalSize;
    }

    /// <summary>Sets the right pane's width from the cursor's position in the split.</summary>
    private void DragTo(float x)
    {
        var max = Math.Max(SideMinWidth, Size.X - BarWidth - LeftMinWidth);
        SideWidth = Math.Clamp(Size.X - x - BarWidth / 2, SideMinWidth, max);
    }

    /// <summary>The bar between the panes: a thin line, brighter while hovered or dragged.</summary>
    private sealed class SplitBar : Control
    {
        private static readonly Color Idle = Color.FromHex("#4a4d5c");
        private static readonly Color Active = Color.FromHex("#ff9f43");

        private readonly SidePaneSplit _owner;
        private bool _dragging;
        private bool _hovered;

        public SplitBar(SidePaneSplit owner)
        {
            _owner = owner;
            MouseFilter = MouseFilterMode.Stop;
            DefaultCursorShape = CursorShape.HResize;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);

            var width = Math.Max(1, (int) (2 * UIScale));
            var x = (PixelSize.X - width) / 2;
            handle.DrawRect(new UIBox2(x, 0, x + width, PixelSize.Y), _dragging || _hovered ? Active : Idle);
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            base.KeyBindDown(args);
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            _dragging = true;
            args.Handle();
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            base.KeyBindUp(args);
            if (args.Function == EngineKeyFunctions.UIClick)
                _dragging = false;
        }

        protected override void MouseMove(GUIMouseMoveEventArgs args)
        {
            base.MouseMove(args);
            if (_dragging)
                _owner.DragTo((args.GlobalPosition - _owner.GlobalPosition).X);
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
    }
}
