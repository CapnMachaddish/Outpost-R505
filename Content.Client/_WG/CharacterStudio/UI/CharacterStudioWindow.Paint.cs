using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Stylesheets;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The Paint room: the pencil and the colors, where a marking sits, and what can be done to a whole drawing.
public sealed partial class CharacterStudioWindow
{
    /// <summary>Swatches of the palette in a row, so that it fits the panel.</summary>
    private const int PaletteColumns = 8;

    private RichTextLabel _paintNote = default!;
    private Control _markingPanel = default!;
    private LineEdit _markingName = default!;
    private OptionButton _placement = default!;
    private Label _placementSummary = default!;
    private Control _placementCells = default!;
    private readonly OptionButton[] _placementAt = new OptionButton[CustomMarkingRules.Facings];
    private CheckBox _largeCanvas = default!;
    private Control _lineRow = default!;
    private Fader _fade = default!;

    private Control BuildPaintRoom()
    {
        _paintNote = new RichTextLabel { HorizontalExpand = true };
        var fold = MakeFold("paint");
        BuildPaintMore(fold);
        return Column(_paintNote, BuildPaintTools(), BuildBrush(), BuildMirrors(), BuildColours(), BuildMarkingPanel(), fold);
    }

    /// <summary>The four tools, each with its name under it.</summary>
    private Control BuildPaintTools()
    {
        var group = new ButtonGroup();
        var row = Row();
        foreach (var (tool, id) in new[]
                 {
                     (Tool.Pencil, "pencil"), (Tool.Eraser, "eraser"), (Tool.Fill, "fill"), (Tool.Picker, "color-pick"),
                 })
        {
            var button = new CustomMarkingIconButton(tool.ToString().ToLowerInvariant(), string.Empty, IconScale)
            {
                ToggleMode = true,
                Group = group,
            };
            button.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
            button.OnPressed += _ => SetTool(tool);
            _toolButtons[tool] = button;
            var name = new Label { Text = StudioTools.Get(id).Label, Align = Label.AlignMode.Center, StyleClasses = { StyleNano.StyleClassLabelSmall } };
            var cell = Wide(Column(button, name));
            cell.SeparationOverride = 1;
            row.AddChild(ToolRow(id, cell));
        }

        return row;
    }

    private Control BuildBrush()
    {
        _smallerBrush = Command("remove", "wg-character-studio-brush-smaller", () => SetBrush(_sketch.Brush - 1));
        _brush = new Label
        {
            Align = Label.AlignMode.Center,
            VerticalAlignment = VAlignment.Center,
            MinWidth = 48,
            MouseFilter = MouseFilterMode.Pass,
            ToolTip = Loc.GetString("wg-character-studio-brush-tooltip"),
        };
        _largerBrush = Command("add", "wg-character-studio-brush-larger", () => SetBrush(_sketch.Brush + 1));
        _brushRow = ToolField("brush", Row(_smallerBrush, _brush, _largerBrush));
        SetBrush(1);
        return _brushRow;
    }

    private Control BuildMirrors()
    {
        _symmetry = ToolCheck("both-halves", false, SetMirror);
        _symmetry.ToolTip = Loc.GetString("wg-custom-marking-editor-symmetry");
        _sideMirror = ToolCheck("both-sides", false, SetSideMirror);
        _sideMirror.ToolTip = Loc.GetString("wg-custom-marking-editor-side-mirror");
        var row = Row(_symmetry, _sideMirror);
        row.SeparationOverride = 16;
        return row;
    }

    /// <summary>The colors drawn with: the character's own, those already used, the palette and how strong they are.</summary>
    private Control BuildColours()
    {
        _colour = new WolfgateColorPicker(true, PaletteColumns) { Color = Color.Black };
        _colour.OnColorChanged += _ => DrawAgain();
        _ownColours = Row();
        FillOwnColours();
        _usedColours = new WrapContainer { SeparationOverride = 2, CrossSeparationOverride = 2, HorizontalExpand = true };
        _noUsedColours = new Label
        {
            Text = Loc.GetString("wg-custom-marking-editor-used-colours-none"),
            ClipText = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { "LabelSubText" },
        };

        _opacity = new Slider { Name = "Opacity", MinValue = 5, MaxValue = 100, Value = 100, MinWidth = 90, VerticalAlignment = VAlignment.Center, HorizontalExpand = true };
        _opacityValue = new FloatSpinBox(1f, 0)
        {
            Name = "OpacityValue",
            MinWidth = 90,
            VerticalAlignment = VAlignment.Center,
            IsValid = value => value >= _opacity.MinValue && value <= _opacity.MaxValue,
            ToolTip = Loc.GetString("wg-custom-marking-editor-opacity-tooltip"),
        };
        _opacityValue.Value = _opacity.Value;
        // Setting the box's value raises nothing, and the slider only reports a change, so the two can't loop.
        _opacity.OnValueChanged += _ => _opacityValue.Value = MathF.Round(_opacity.Value);
        _opacityValue.OnValueChanged += args => _opacity.Value = args.Value;

        return Column(
            Mark("colors", Column(
                Field("wg-studio-own-colors", _ownColours),
                Row(FieldName("wg-character-studio-used-colours"), _usedColours, _noUsedColours),
                _colour)),
            ToolField("strength", Row(_opacity, _opacityValue)));
    }

    private Control BuildMarkingPanel()
    {
        _markingName = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-custom-marking-default-name"),
            IsValid = text => text.Length <= CustomMarkingRules.MaxNameLength,
        };
        _markingName.OnTextEntered += _ => RenameMarking();
        _markingName.OnFocusExit += _ => RenameMarking();
        _placement = Options<CustomMarkingPlacement>("wg-custom-marking-placement", placement =>
            EditMarking(marking => marking with { Placement = placement, Sides = 0 }));
        _placementSummary = new Label
        {
            Text = Loc.GetString("wg-custom-marking-editor-sides-short"),
            ClipText = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
        return _markingPanel = Column(
            ToolField("marking-name", _markingName),
            ToolField("placement", _placement),
            _placementSummary,
            BuildLayerButtons());
    }

    /// <summary>What of a marking is drawn on. Hidden while there is nothing to choose between.</summary>
    private Control BuildLayerButtons()
    {
        var group = new ButtonGroup();
        var layers = Row();
        layers.SeparationOverride = 2;
        foreach (var layer in Enum.GetValues<ArtLayer>())
        {
            if (layer == ArtLayer.Erase && !_markings.EraseEnabled || layer == ArtLayer.Glow && !_markings.GlowEnabled)
                continue;

            var button = new Button
            {
                Text = Loc.GetString($"wg-custom-marking-layer-{layer.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                Group = group,
                HorizontalExpand = true,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            button.OnPressed += _ => SetLayer(layer);
            _layerButtons[layer] = button;
            layers.AddChild(button);
        }

        return _layerBox = ToolBlock("painting", layers);
    }

    /// <summary>What few need while drawing: a place for each view, and what is done to a whole drawing at once.</summary>
    private void BuildPaintMore(StudioFold fold)
    {
        _placementCells = BuildPlacementViews();
        _fade = MakeFader();

        var shift = Row();
        foreach (var (direction, dx, dy) in new[] { ("left", -1, 0), ("right", 1, 0), ("up", 0, -1), ("down", 0, 1) })
        {
            var button = new CustomMarkingIconButton(direction, string.Empty, IconScale);
            button.OnPressed += _ => Nudge(dx, dy);
            _nudges.Add((button, direction));
            shift.AddChild(button);
        }

        _flipButton = Wide(ToolButton("flip", Flip));
        _clearButton = Wide(ToolButton("clear", ClearFacing));
        _mirrorButton = ToolButton("copy-side", CopyToOtherSide);
        _lineLeft = LineButton("caret-left", "wg-character-studio-mirror-line-left", -1);
        _lineRight = LineButton("caret-right", "wg-character-studio-mirror-line-right", 1);
        _lineRow = ToolField("middle-line", Row(_lineLeft, _lineRight));
        _lineRow.Visible = false;
        _largeCanvas = ToolCheck("large-canvas", false, on => SetCanvas(on ? CustomMarkingRules.LargeFrameSize : CustomMarkingRules.FrameSize));
        fold.Put(
            _placementCells,
            _fade.Row,
            ToolField("shift", shift),
            _lineRow,
            Row(_flipButton, _clearButton),
            _mirrorButton,
            _largeCanvas,
            Row(Wide(ToolButton("import", Import)), Wide(ToolButton("export", Export))));
        fold.Count(_placementCells, () => PickedMarking is { Sides: not 0 });
        // A blank layer has nothing that could be fainter.
        fold.Count(_fade.Row, () => CanFade && Percent(AlphaOf(_doc.Body, _doc.Markings)) is > 0 and < FullFade);
        fold.Count(_lineRow, () => _lineShift[Facing] != 0);
        fold.Count(_largeCanvas, () => _largeCanvas.Pressed);
    }

    private Control BuildPlacementViews()
    {
        var cells = new GridContainer { Columns = 2, HSeparationOverride = 4 };
        for (var f = 0; f < _placementAt.Length; f++)
        {
            var facing = f;
            var places = new OptionButton();
            foreach (var choice in CustomMarkingSides.Choices)
            {
                places.AddItem(Loc.GetString(CustomMarkingPlacementNames.Name(choice)), (int) choice);
            }

            places.OnItemSelected += args => EditMarking(marking =>
            {
                var (placement, sides) = CustomMarkingSides.Set(marking.Placement, marking.Sides, facing, (CustomMarkingPlacement) args.Id);
                return marking with { Placement = placement, Sides = sides };
            });
            _placementAt[f] = places;
            var cell = Column(FieldLabel(FacingNames[f]), places);
            cell.SetWidth = (RightWidth - 44) / 2;
            cells.AddChild(cell);
        }

        var block = ToolBlock("placement-views", cells);
        block.ToolTip = Loc.GetString("wg-custom-marking-editor-sides-tooltip");
        return block;
    }

    private Fader MakeFader()
    {
        var slider = new Slider
        {
            Name = "LayerFade",
            MinValue = MinFade,
            MaxValue = FullFade,
            Value = FullFade,
            MinWidth = 90,
            VerticalAlignment = VAlignment.Center,
            HorizontalExpand = true,
        };
        var value = new Label { MinWidth = 40, Align = Label.AlignMode.Right, Text = FadeText(FullFade) };
        var fader = new Fader(slider, value, ToolField("fade", Row(slider, value)));
        slider.OnValueChanged += _ => Fade(fader);
        return fader;
    }

    private void FillPaint()
    {
        _paintNote.Visible = !CanDraw;
        if (!CanDraw)
            _paintNote.SetMessage(NothingPicked is { } reason && (OffLoop || PickedMarking != null) ? reason : Loc.GetString("wg-studio-paint-none"));

        _markingPanel.Visible = PickedMarking != null;
        _placementCells.Visible = PickedMarking is { } marking && CustomMarkingSides.CanVary(marking.Placement);
        _largeCanvas.Visible = false;
        _fade.Row.ToolTip = Loc.GetString(PickedPart != null ? "wg-character-studio-part-fade-tooltip" : "wg-character-studio-marking-fade-tooltip");
        FillFade(_fade);
    }
}