using System.Numerics;
using Content.Client._WG.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>Where a dragged row would land: on another row, or beside it.</summary>
public enum StudioDrop : byte
{
    None,
    Onto,
    Before,
    After,
}

/// <summary>
/// The body's parts as a tree, what hangs from what indented under it, and the markings under that. Clicking a row
/// picks it; dragging a part onto another row attaches it there, and between rows moves it.
/// </summary>
public sealed class StudioLayerTree : BoxContainer
{
    private readonly List<StudioLayerRow> _rows = new();

    /// <summary>How many rows and notes are listed so far.</summary>
    private int _listed;

    /// <summary>A row was clicked.</summary>
    public event Action<StudioPick>? Picked;

    /// <summary>A row's visibility toggle was pressed, with what it is now.</summary>
    public event Action<StudioPick, bool>? ShownToggled;

    /// <summary>The cursor is over a row, or over none.</summary>
    public event Action<StudioPick?>? Hovered;

    /// <summary>A part was let go over a row: the part, the row and where on it.</summary>
    public event Action<int, StudioPick, StudioDrop>? Dropped;

    /// <summary>Whether a part may be let go there.</summary>
    public Func<int, StudioPick, StudioDrop, bool>? CanDrop;

    public StudioLayerTree()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 1;
        HorizontalExpand = true;
    }

    public IReadOnlyList<StudioLayerRow> Rows => _rows;

    /// <summary>
    /// Starts listing the layers again. A row that is the same layer as before stays the same control, so a click that
    /// changes the list on its way, as leaving the name box does, still lands on it.
    /// </summary>
    public void Begin()
    {
        _rows.Clear();
        _listed = 0;
    }

    /// <summary>Drops what was listed before and isn't now.</summary>
    public void End()
    {
        while (ChildCount > _listed)
        {
            RemoveChild(ChildCount - 1);
        }
    }

    /// <summary>Puts a control next in the list, before what was listed there.</summary>
    private void Put(Control control)
    {
        AddChild(control);
        control.SetPositionInParent(_listed);
    }

    /// <param name="chips">Short notes shown after the name, such as what the part does.</param>
    /// <param name="shown">Whether the layer is shown, for a row that can be hidden.</param>
    public void Add(StudioPick pick, int indent, string name, string chips, string tooltip, bool picked, bool? shown)
    {
        var before = _listed < ChildCount ? GetChild(_listed) as StudioLayerRow : null;
        if (before == null || before.Layer != pick || !before.Fits(indent, shown))
        {
            before = new StudioLayerRow(this, pick, indent, shown);
            Put(before);
        }

        before.Fill(name, chips, shown, picked);
        before.ToolTip = tooltip;
        _rows.Add(before);
        _listed++;
    }

    /// <summary>A line between rows that can't be picked: a heading, or a part of the species' own body.</summary>
    public void AddNote(int indent, string text, string style)
    {
        var margin = new Thickness(6 + indent * StudioLayerRow.Indent, 1, 0, 1);
        if (_listed < ChildCount && GetChild(_listed) is StudioText before && before.Margin == margin && before.HasStyleClass(style))
            before.Text = text;
        else
            Put(new StudioText(true) { Text = text, Margin = margin, StyleClasses = { style } });

        _listed++;
    }

    internal void Pick(StudioPick pick)
    {
        Picked?.Invoke(pick);
    }

    internal void ToggleShown(StudioPick pick, bool shown)
    {
        ShownToggled?.Invoke(pick, shown);
    }

    internal void Hover(StudioPick? pick)
    {
        Hovered?.Invoke(pick);
    }

    /// <summary>Follows a dragged part to a point on the screen, and lets it go there when the drag is over.</summary>
    public void Drag(int part, Vector2 at, bool letGo)
    {
        StudioLayerRow? target = null;
        var drop = StudioDrop.None;
        // Rows scrolled out of view aren't there to be dropped on.
        var inView = Parent == null || UIBox2.FromDimensions(Parent.GlobalPosition, Parent.Size).Contains(at);
        foreach (var row in _rows)
        {
            row.Drop = StudioDrop.None;
            var y = at.Y - row.GlobalPosition.Y;
            if (!inView || y < 0 || y >= row.Height)
                continue;

            // The top and bottom quarters of a part's row are between it and its neighbours.
            drop = row.Layer.Kind != StudioPickKind.Part ? StudioDrop.Onto
                : y < row.Height / 4 ? StudioDrop.Before
                : y >= row.Height * 3 / 4 ? StudioDrop.After
                : StudioDrop.Onto;

            if (CanDrop?.Invoke(part, row.Layer, drop) == false)
                drop = StudioDrop.None;

            target = row;
        }

        if (target == null || drop == StudioDrop.None)
            return;

        if (letGo)
            Dropped?.Invoke(part, target.Layer, drop);
        else
            target.Drop = drop;
    }
}

/// <summary>A row's name and the notes after it, which are left out where the name leaves them no room.</summary>
public sealed class StudioRowText : Control
{
    private const float Gap = 4;

    private readonly StudioText _name;
    private readonly Control _notes;

    public StudioRowText(StudioText name, Control notes)
    {
        _name = name;
        _notes = notes;
        RectClipContent = true;
        AddChild(name);
        AddChild(notes);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _name.Measure(Vector2Helpers.Infinity);
        _notes.Measure(Vector2Helpers.Infinity);
        // Asks for no width of its own, so a long name doesn't stretch the list.
        return new Vector2(0, MathF.Max(_name.DesiredSize.Y, _notes.DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var name = MathF.Min(MathF.Ceiling(_name.WholeWidth), finalSize.X);
        var notes = finalSize.X - name - Gap;
        if (notes < _notes.DesiredSize.X)
            notes = 0;

        _name.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(name, finalSize.Y)));
        _notes.Arrange(UIBox2.FromDimensions(new Vector2(finalSize.X - notes, 0), new Vector2(notes, finalSize.Y)));
        return finalSize;
    }
}

/// <summary>One row of the layer list.</summary>
public sealed class StudioLayerRow : ContainerButton
{
    public const int Indent = 14;

    /// <summary>How far the cursor moves with the button down before it is a drag and not a click.</summary>
    private const float DragStart = 5;

    private static readonly Color DropLine = Color.FromHex("#4FD3FF");

    private readonly StudioLayerTree _tree;
    private readonly int _indent;
    private readonly CheckBox? _shown;
    private readonly StudioText _name;
    private readonly Label _chips;
    private bool _picked;
    private Vector2? _pressedAt;
    private bool _dragging;

    public readonly StudioPick Layer;

    /// <summary>Where a dragged part would land on this row, marked on it.</summary>
    internal StudioDrop Drop;

    public StudioLayerRow(StudioLayerTree tree, StudioPick layer, int indent, bool? shown)
    {
        _tree = tree;
        _indent = indent;
        Layer = layer;
        ToggleMode = true;
        HorizontalExpand = true;
        AddStyleClass(StyleClassButton);
        AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        if (indent > 0)
            row.AddChild(new Control { MinWidth = indent * Indent });

        if (shown != null)
        {
            _shown = new CheckBox
            {
                ToolTip = Loc.GetString("wg-character-studio-layer-shown"),
                VerticalAlignment = VAlignment.Center,
            };
            _shown.OnToggled += args => _tree.ToggleShown(Layer, args.Pressed);
            row.AddChild(_shown);
        }

        _name = new StudioText { VerticalAlignment = VAlignment.Center };
        _chips = new Label
        {
            RectClipContent = true,
            Align = Label.AlignMode.Right,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
        row.AddChild(new StudioRowText(_name, _chips) { HorizontalExpand = true });
        AddChild(row);
    }

    /// <summary>Whether the row is laid out for that indent, and has a toggle if one is needed.</summary>
    internal bool Fits(int indent, bool? shown)
    {
        return _indent == indent && _shown != null == shown.HasValue;
    }

    internal void Fill(string name, string chips, bool? shown, bool picked)
    {
        _name.Text = name;
        _chips.Text = chips;
        _picked = picked;
        Pressed = picked;
        if (_shown != null)
            _shown.Pressed = shown == true;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _pressedAt = args.RelativePosition;
        _dragging = false;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_pressedAt is not { } from || Layer.Kind != StudioPickKind.Part)
            return;

        _dragging |= (args.RelativePosition - from).Length() >= DragStart;
        if (_dragging)
            _tree.Drag(Layer.Id, GlobalPosition + args.RelativePosition, false);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || _pressedAt == null)
            return;

        _pressedAt = null;
        if (_dragging)
            _tree.Drag(Layer.Id, GlobalPosition + args.RelativePosition, true);
        else
            _tree.Pick(Layer);

        // Letting go toggles the button, whatever came of it.
        Pressed = _picked;
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        _tree.Hover(Layer);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _tree.Hover(null);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var line = MathF.Max(2, MathF.Round(2 * UIScale));
        switch (Drop)
        {
            case StudioDrop.Onto:
                handle.DrawRect(PixelSizeBox, DropLine, false);
                break;
            case StudioDrop.Before:
                handle.DrawRect(new UIBox2(0, 0, PixelSize.X, line), DropLine);
                break;
            case StudioDrop.After:
                handle.DrawRect(new UIBox2(0, PixelSize.Y - line, PixelSize.X, PixelSize.Y), DropLine);
                break;
        }
    }
}
