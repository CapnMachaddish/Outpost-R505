using System.Linq;
using System.Numerics;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Stylesheets;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._WG.CharacterStudio.UI;

// Drawing on the picked layer: the tools, the colours and what each stroke does. A part's art is drawn on as a
// marking's is, on a canvas of the body's size; a finished stroke goes into the document as one step.
public sealed partial class CharacterStudioWindow
{
    /// <summary>What of a marking the canvas, the tools and the facing buttons change. A part only has its drawing.</summary>
    private enum ArtLayer
    {
        /// <summary>The marking's pixels.</summary>
        Drawing,

        /// <summary>What the marking erases from the body under it.</summary>
        Erase,

        /// <summary>Which drawn pixels glow.</summary>
        Glow,
    }

    private enum Tool
    {
        Pencil,
        Eraser,
        Fill,
        Picker,
    }

    /// <summary>How many of the colours the layer is drawn in are offered to pick again.</summary>
    private const int MaxUsedColours = 12;

    private CustomMarkingSketch _sketch = new(new CustomMarkingArt());

    /// <summary>The art as it is in the document, which a finished stroke is compared with.</summary>
    private CustomMarkingArt _committed = new();

    /// <summary>The body pixels erased by the character's other markings, and what those draw over solidly.</summary>
    private readonly byte[] _othersErase = new byte[CustomMarkingRules.EraseBytes];

    private readonly byte[] _othersSolid = new byte[CustomMarkingRules.EraseBytes];

    /// <summary>Everything erased from the body shown: by the other markings and by this one as it stands.</summary>
    private readonly byte[] _erase = new byte[CustomMarkingRules.EraseBytes];

    private readonly Dictionary<ArtLayer, Button> _layerButtons = new();
    private readonly Dictionary<Tool, CustomMarkingIconButton> _toolButtons = new();
    private readonly Dictionary<StudioMode, Button> _modeButtons = new();
    private readonly List<(CustomMarkingIconButton Button, string Direction)> _nudges = new();
    private readonly List<Rgba32> _usedColourList = new();

    private CustomMarkingCanvas _canvas = default!;
    private StudioCanvasHost _canvasHost = default!;
    private CustomMarkingBodySampler _sampler = default!;
    private Label _canvasHeading = default!;
    private RichTextLabel _toolHint = default!;
    private Control _hintBox = default!;
    private Control _layerBox = default!;
    private WolfgateColorPicker _colour = default!;
    private Slider _opacity = default!;
    private FloatSpinBox _opacityValue = default!;
    private BoxContainer _ownColours = default!;
    private BoxContainer _usedColours = default!;
    private Label _noUsedColours = default!;
    private CustomMarkingIconButton _symmetry = default!;
    private Label _brush = default!;
    private CustomMarkingIconButton _smallerBrush = default!;
    private CustomMarkingIconButton _largerBrush = default!;
    private BoxContainer _brushRow = default!;
    private CustomMarkingIconButton _sideMirror = default!;
    private CustomMarkingIconButton _flipButton = default!;
    private CustomMarkingIconButton _mirrorButton = default!;
    private CustomMarkingIconButton _clearButton = default!;
    private ContainerButton _lineLeft = default!;
    private ContainerButton _lineRight = default!;
    private CheckBox _showBody = default!;
    private CheckBox _showHair = default!;
    private CheckBox _dressed = default!;
    private CheckBox _isolate = default!;
    private CheckBox _showBones = default!;
    private CheckBox _fadeItems = default!;

    private ArtLayer _layer = ArtLayer.Drawing;
    private Tool _tool = Tool.Pencil;

    /// <summary>Whether the sketch is being changed by a stroke or a drag that isn't in the document yet.</summary>
    private bool _stroking;

    /// <summary>Where the stroke being drawn last reached.</summary>
    private Vector2i? _last;

    /// <summary>Where the last stroke on this facing ended, which Shift+click draws a straight line from.</summary>
    private Vector2i? _lineEnd;

    /// <summary>Whether the stroke being drawn only picks a colour or a layer.</summary>
    private bool _picking;

    /// <summary>How far the mirror line was moved off the body's middle in each facing, in half pixels.</summary>
    private readonly int[] _lineShift = new int[CustomMarkingRules.Facings];

    /// <summary>The frame shown and drawn on.</summary>
    private int _frame;

    /// <summary>Whether the marking picked erases more of the body than a body may lose.</summary>
    private bool _erasedTooMuch;

    private CustomMarkingArt Art => _sketch.Art;

    private int Facing => _canvas.Facing;

    /// <summary>Whether something is picked that can be drawn on.</summary>
    private bool CanDraw => PickedPart != null && !OffLoop || PickedMarking?.Art != null;

    /// <summary>Where the picked marking is drawn in the facing shown.</summary>
    private CustomMarkingPlacement Placement => PickedMarking?.PlacementAt(Facing) ?? CustomMarkingPlacement.Skin;

    /// <summary>Whether the body shown is drawn without what markings erase: a species body under 32 art, with erasing allowed.</summary>
    private bool ErasesBody => _markings.EraseEnabled && _doc.Body == null && Art.Size == CustomMarkingRules.FrameSize;

    private void InitializeDrawing()
    {
        _canvas = new CustomMarkingCanvas(0, true) { ShowGrid = true };
        _canvas.Stroke += OnStroke;
        _canvas.StrokeEnded += EndStroke;
        _canvas.Overlay = DrawOverlay;
        _canvasHost = new StudioCanvasHost(_canvas);
        _canvasHeading = Heading(FacingNames[0]);
        _canvasHeading.HorizontalExpand = true;
        _canvasHeading.VAlign = Label.VAlignMode.Center;
        _toolHint = new RichTextLabel { HorizontalExpand = true };
        _sampler = new CustomMarkingBodySampler();
        UserInterfaceManager.RootControl.AddChild(_sampler);
    }

    private Control BuildCentre()
    {
        // What the cursor does on the canvas, and what of a marking it does it to.
        var modeGroup = new ButtonGroup();
        var modes = Row();
        modes.SeparationOverride = 0;
        foreach (var mode in Enum.GetValues<StudioMode>())
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-character-studio-mode-{mode.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                Group = modeGroup,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            // Joined and small, because otherwise they are wider than the canvas on a small screen.
            button.AddStyleClass(StyleBase.ButtonOpenBoth);
            button.Label.AddStyleClass(StyleNano.StyleClassLabelSmall);
            button.OnPressed += _ => SetMode(mode);
            _modeButtons[mode] = button;
            modes.AddChild(button);
        }

        var layerGroup = new ButtonGroup();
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
                Group = layerGroup,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            button.OnPressed += _ => SetLayer(layer);
            _layerButtons[layer] = button;
            layers.AddChild(button);
        }

        _layerBox = layers;
        // The layers are hidden while there is nothing to pick between, the facing never is.
        var second = Row(_canvasHeading, layers, BuildBrush());
        second.MinHeight = 30;
        // Wrapping text asks for all the width it could use; this leaves it what the canvas has.
        _hintBox = new ScrollContainer { HScrollEnabled = false, Children = { _toolHint } };
        var centre = Column(modes, second, _canvasHost, _hintBox);
        centre.HorizontalExpand = true;
        var content = Row(BuildTools(), centre);
        content.SeparationOverride = 8;
        var card = Card(content);
        card.HorizontalExpand = true;
        return card;
    }

    /// <summary>The hint gets a third line where the window has the height, and otherwise scrolls rather than shrink the canvas.</summary>
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _hintBox.MinHeight = availableSize.Y < WantedSize.Y - 60 ? 36 : 58;
        return base.MeasureOverride(availableSize);
    }

    /// <summary>
    /// The brush size, in the row over the canvas: the tools are three buttons wide, and a row more anywhere else would
    /// crowd a small screen.
    /// </summary>
    private Control BuildBrush()
    {
        _smallerBrush = Command("remove", "wg-character-studio-brush-smaller", () => SetBrush(_sketch.Brush - 1));
        _brush = new Label
        {
            Align = Label.AlignMode.Center,
            VerticalAlignment = VAlignment.Center,
            MinWidth = 36,
            MouseFilter = MouseFilterMode.Pass,
            ToolTip = Loc.GetString("wg-character-studio-brush-tooltip"),
        };
        _largerBrush = Command("add", "wg-character-studio-brush-larger", () => SetBrush(_sketch.Brush + 1));
        // No label: with a marking's layers beside it, the row is as wide as the canvas allows. The tooltip names it.
        _brushRow = Row(_smallerBrush, _brush, _largerBrush);
        _brushRow.SeparationOverride = 2;
        _brushRow.HorizontalExpand = true;
        _brushRow.Align = BoxContainer.AlignMode.End;
        SetBrush(1);
        return _brushRow;
    }

    /// <summary>Tools, in blocks three wide down the left of the canvas: drawing, what can be done to the facing shown, and the view.</summary>
    private Control BuildTools()
    {
        var toolGroup = new ButtonGroup();
        var drawing = ToolGrid();
        foreach (var tool in Enum.GetValues<Tool>())
        {
            var button = new CustomMarkingIconButton(tool.ToString().ToLowerInvariant(), string.Empty, IconScale)
            {
                ToggleMode = true,
                Group = toolGroup,
            };
            button.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
            button.OnPressed += _ => SetTool(tool);
            _toolButtons[tool] = button;
            drawing.AddChild(button);
        }

        _symmetry = new CustomMarkingIconButton("symmetry", Loc.GetString("wg-custom-marking-editor-symmetry"), IconScale) { ToggleMode = true };
        _symmetry.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        _symmetry.OnToggled += args => SetMirror(args.Pressed);
        drawing.AddChild(_symmetry);

        _sideMirror = new CustomMarkingIconButton("sides", Loc.GetString("wg-custom-marking-editor-side-mirror"), IconScale) { ToggleMode = true };
        _sideMirror.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        _sideMirror.OnToggled += args => SetSideMirror(args.Pressed);
        drawing.AddChild(_sideMirror);

        var facingTools = ToolGrid();
        foreach (var (direction, dx, dy) in new[] { ("left", -1, 0), ("right", 1, 0), ("up", 0, -1), ("down", 0, 1) })
        {
            var button = new CustomMarkingIconButton(direction, string.Empty, IconScale);
            button.OnPressed += _ => Nudge(dx, dy);
            _nudges.Add((button, direction));
            facingTools.AddChild(button);
        }

        _flipButton = new CustomMarkingIconButton("flip", string.Empty, IconScale);
        _flipButton.OnPressed += _ => Flip();
        _mirrorButton = new CustomMarkingIconButton("mirror", string.Empty, IconScale);
        _mirrorButton.OnPressed += _ => CopyToOtherSide();
        _clearButton = new CustomMarkingIconButton("trash", string.Empty, IconScale);
        _clearButton.OnPressed += _ => ClearFacing();
        facingTools.AddChild(_flipButton);
        facingTools.AddChild(_mirrorButton);
        facingTools.AddChild(_clearButton);
        _lineLeft = LineButton("caret-left", "wg-character-studio-mirror-line-left", -1);
        _lineRight = LineButton("caret-right", "wg-character-studio-mirror-line-right", 1);
        facingTools.AddChild(_lineLeft);
        facingTools.AddChild(_lineRight);

        _showBody = Check("wg-character-studio-view-body", "wg-character-studio-view-body-tooltip", true, _ => UpdateBody());
        _showHair = Check("wg-character-studio-view-hair", "wg-custom-marking-editor-show-hair-tooltip", true, _ => UpdateBody());
        _dressed = Check("wg-character-studio-view-dressed", "wg-character-studio-view-dressed-tooltip", false, _ => UpdateStack());
        _isolate = Check("wg-character-studio-view-isolate", "wg-character-studio-view-isolate-tooltip", false, _ => UpdateStack());
        _showBones = Check("wg-character-studio-view-bones", "wg-character-studio-view-bones-tooltip", true, _ => { });
        _fadeItems = Check("wg-character-studio-view-fade-items", "wg-character-studio-view-fade-items-tooltip", false, _ => { });
        var grid = Check("wg-character-studio-view-grid", "wg-character-studio-view-grid-tooltip", true, on => _canvas.ShowGrid = on);
        var view = Column(_showBody, _showHair, _dressed, _isolate, _showBones, _fadeItems, grid);
        view.SeparationOverride = 1;

        return Column(
            ToolBlock("wg-custom-marking-editor-group-draw", drawing),
            ToolBlock("wg-custom-marking-editor-group-facing", facingTools),
            ToolBlock("wg-character-studio-view", view));
    }

    /// <summary>The colours drawn with: the palette, the character's own colours beside it, the opacity, and those already used.</summary>
    private Control BuildColours()
    {
        _colour = new WolfgateColorPicker { Color = Color.Black, VerticalAlignment = VAlignment.Center };
        _colour.OnColorChanged += _ => DrawAgain();
        var colours = Column(_colour);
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

        _ownColours = Row();
        FillOwnColours();
        var strength = Row(_ownColours);
        strength.AddChild(FieldLabel("wg-custom-marking-editor-opacity"));
        strength.AddChild(_opacity);
        strength.AddChild(_opacityValue);
        colours.AddChild(strength);

        _usedColours = Row();
        _usedColours.SeparationOverride = 2;
        _noUsedColours = new Label
        {
            Text = Loc.GetString("wg-custom-marking-editor-used-colours-none"),
            ClipText = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { "LabelSubText" },
        };
        colours.AddChild(Row(FieldLabel("wg-character-studio-used-colours"), _usedColours, _noUsedColours));
        return colours;
    }

    /// <summary>Offers the character's own colours to draw in.</summary>
    private void FillOwnColours()
    {
        _ownColours.RemoveAllChildren();
        if (_character is not { } character)
            return;

        foreach (var (colour, name) in new[]
                 {
                     (character.Appearance.SkinColor, "skin"),
                     (character.Appearance.HairColor, "hair"),
                     (character.Appearance.FacialHairColor, "facial-hair"),
                     (character.Appearance.EyeColor, "eyes"),
                 })
        {
            _ownColours.AddChild(Swatch(colour, Loc.GetString($"wg-custom-marking-editor-colour-{name}"),
                () => _colour.Color = colour.WithAlpha(1f)));
        }
    }

    /// <summary>A block of icon buttons, three to a row.</summary>
    private static GridContainer ToolGrid()
    {
        return new GridContainer { Columns = 3, HSeparationOverride = 4, VSeparationOverride = 4 };
    }

    /// <summary>A block of tools under a small heading saying what they are for.</summary>
    private static BoxContainer ToolBlock(string loc, Control grid)
    {
        var heading = FieldLabel(loc);
        heading.Align = Label.AlignMode.Center;
        var block = Column(heading, grid);
        block.SeparationOverride = 2;
        return block;
    }

    private static CustomMarkingIconButton Command(string icon, string loc, Action act)
    {
        var button = new CustomMarkingIconButton(icon, Loc.GetString(loc), IconScale);
        button.OnPressed += _ => act();
        return button;
    }

    /// <summary>A button that moves the mirror line, shown only while there is one.</summary>
    private ContainerButton LineButton(string icon, string loc, int by)
    {
        var glyph = WGFontAwesome.Label(icon);
        glyph.HorizontalAlignment = HAlignment.Center;
        var button = new ContainerButton
        {
            StyleClasses = { ContainerButton.StyleClassButton, StyleWolfgate.StyleClassCreatorIconButton },
            ToolTip = Loc.GetString(loc),
            Visible = false,
            Children = { glyph },
        };
        button.OnPressed += _ => ShiftMirror(by);
        return button;
    }

    private Control Swatch(Color color, string tooltip, Action picked)
    {
        var swatch = new ContainerButton
        {
            StyleClasses = { WolfgateColorPicker.StyleClassSwatch },
            ToolTip = tooltip,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = new StyleBoxFlat(color),
                    MinSize = new Vector2(20, 20),
                    Margin = new Thickness(2),
                },
            },
        };
        swatch.OnPressed += _ =>
        {
            picked();
            DrawAgain();
        };
        return swatch;
    }

    /// <summary>Takes the picked layer's art from the document to draw on.</summary>
    private void LoadSketch()
    {
        var art = PickedPart != null && ShownBody is { } body
            ? CustomMarkingArt.FromPixels(body.Parts[_pick.Id].Pixels, size: body.Canvas)
            : PickedMarking?.Art;

        // Nothing to draw on: a blank canvas the size of the body keeps the rest of the window working.
        art ??= new CustomMarkingArt(_doc.Body?.Canvas ?? CustomMarkingRules.FrameSize);
        var resized = art.Size != Art.Size;
        _sketch = new CustomMarkingSketch(art) { Mirror = _sketch.Mirror, SideMirror = _sketch.SideMirror, Brush = _sketch.Brush };
        _committed = art;
        _bakedArt = art;
        _canvas.Art = Art;
        _sampler.Size = Art.Size;
        ShowFrame(_frame);
        if (resized)
        {
            _lineEnd = null;
            _canvasHost.InvalidateArrange();
        }

        if (PickedMarking == null || _layer == ArtLayer.Erase && EraseReason != null)
            _layer = ArtLayer.Drawing;

        CollectOthers();
        UpdateBody();
    }

    /// <summary>Why nothing can be erased with the art picked, or null when it can: masks are only for a species body.</summary>
    private string? EraseReason => _doc.Body != null ? Loc.GetString("wg-character-studio-reason-erase")
        : Art.Size != CustomMarkingRules.FrameSize ? Loc.GetString("wg-character-studio-reason-erase-canvas")
        : null;

    /// <summary>What the character's other markings erase and draw over, which counts towards how much may be erased.</summary>
    private void CollectOthers()
    {
        Array.Clear(_othersErase);
        Array.Clear(_othersSolid);
        foreach (var marking in _doc.Markings)
        {
            if (marking.Art is not { } art || art.Size != CustomMarkingRules.FrameSize || marking == PickedMarking)
                continue;

            CustomMarkingErase.Add(_othersErase, art.Erase);
            CustomMarkingErase.Add(_othersSolid, art.Solid());
        }
    }

    /// <summary>Puts what was drawn into the document, as one step, if it changed anything.</summary>
    private void Commit()
    {
        var moved = _movedBy;
        _movedBy = null;
        if (PickedPart != null)
        {
            // A part moved off the canvas in a frame shows nothing to change, and is moved back all the same.
            var moves = moved is { } step && step != Vector2i.Zero && (PoseFrame != null || MovesMore(_pick.Id));
            if (Art.SamePixels(_committed) && !moves)
                return;

            var pixels = (byte[]) Art.Pixels.Clone();
            var index = _pick.Id;
            if (PoseFrame != null)
            {
                _doc.EditBody(body =>
                {
                    var frame = FramesOf(body)![_pose];
                    if (moved is { } by)
                        StudioBody.Pose(body, frame, index, Moves(by), _withAttached.Pressed);
                    else
                        frame.Ensure(index).Pixels = pixels;
                });
                // What a move takes off the canvas isn't lost, so the art is taken from the body again.
                LoadSketch();
                Changed();
                return;
            }

            _doc.EditBody(body =>
            {
                body.Parts[index].Pixels = pixels;
                if (moved is not { } by)
                    return;

                StudioBody.MoveRedrawn(body, index, Moves(by));
                MoveAttached(body, index, by);
            });
        }
        else if (PickedMarking?.Art != null)
        {
            if (Art.Same(_committed))
                return;

            var art = Art.Clone();
            _doc.EditMarking(_pick.Id, marking => marking with { Art = art, Hash = null });
        }
        else
        {
            return;
        }

        _committed = Art.Clone();
        Changed();
    }

    /// <summary>Runs one edit of the art as a single step.</summary>
    private void Change(Action<CustomMarkingArt> edit)
    {
        if (!CanDraw)
            return;

        EndStroke();
        edit(Art);
        Commit();
    }

    /// <summary>
    /// Left click does what the tool does on the layer picked and right click takes it back. Alt+click picks a colour
    /// with any tool, Shift+click starts the line where the last one ended, and Ctrl+click picks the layer there.
    /// </summary>
    private void OnStroke(CustomMarkingStroke stroke)
    {
        var pixel = stroke.Pixel;
        if (stroke.Start)
        {
            // Once the stroke is under way this would end it.
            FlushColour();
            StopPlaying();
            _picking = false;
            if (stroke.Ctrl)
            {
                Pick(LayerAt(pixel));
                // Set last, as picking a layer ends what was under way.
                _picking = true;
                return;
            }
        }

        if (_picking)
            return;

        if (_mode != StudioMode.Draw)
        {
            OnDrag(stroke);
            return;
        }

        if (!CanDraw)
            return;

        if (stroke.Start)
        {
            if (stroke.Alt || _tool == Tool.Picker && !stroke.Erase)
            {
                if (Art.OnCanvas(pixel.X, pixel.Y) && PickColour(pixel) && !stroke.Alt)
                    DrawAgain();

                _picking = true;
                return;
            }

            _stroking = true;
            _last = stroke.Shift ? _lineEnd : null;
        }

        if (!_stroking)
            return;

        var add = !stroke.Erase && _tool != Tool.Eraser;
        if (_tool == Tool.Fill)
        {
            if (stroke.Start)
                Fill(pixel, add);

            return;
        }

        // A fast drag skips pixels, so each move draws the line from the last one.
        Line(_last ?? pixel, pixel, add);
        _last = pixel;
        _lineEnd = pixel;
    }

    /// <summary>Finishes the stroke or drag under way, if there is one.</summary>
    private void EndStroke()
    {
        _last = null;
        _picking = false;
        EndDrag();
        FlushColour();
        if (!_stroking)
            return;

        _stroking = false;
        Commit();
    }

    private void Line(Vector2i from, Vector2i to, bool add)
    {
        switch (_layer)
        {
            case ArtLayer.Erase:
                _sketch.EraseLine(Facing, from, to, add);
                UpdateErase();
                break;
            case ArtLayer.Glow:
                _sketch.GlowLine(_frame, Facing, from, to, add);
                break;
            default:
                _sketch.Line(_frame, Facing, from, to, add ? Ink() : default);
                break;
        }
    }

    private void Fill(Vector2i pixel, bool add)
    {
        if (_layer == ArtLayer.Glow)
            _sketch.GlowFill(_frame, Facing, pixel.X, pixel.Y, add);
        else if (_layer == ArtLayer.Drawing)
            _sketch.Fill(_frame, Facing, pixel.X, pixel.Y, add ? Ink() : default);
    }

    /// <summary>Takes the colour at a pixel: what is drawn there, or else the body showing through.</summary>
    private bool PickColour(Vector2i pixel)
    {
        if (Art.GetPixel(_frame, Facing, pixel.X, pixel.Y) is { A: > 0 } drawn)
        {
            SetInk(drawn);
            return true;
        }

        if (!_sampler.TryGetColor(pixel.X, pixel.Y, out var body))
            return false;

        _colour.Color = body;
        _opacity.Value = _opacity.MaxValue;
        return true;
    }

    private Rgba32 Ink()
    {
        return CustomMarkingArt.ToPixel(_colour.Color.WithAlpha(_opacity.Value / 100f));
    }

    /// <summary>Takes up a drawn pixel's colour and opacity.</summary>
    private void SetInk(Rgba32 pixel)
    {
        _colour.Color = CustomMarkingArt.ToColor(pixel).WithAlpha(1f);
        _opacity.Value = MathF.Max(_opacity.MinValue, pixel.A * 100f / byte.MaxValue);
    }

    /// <summary>Goes back to drawing with the pencil once a colour is chosen, from the palette or off the canvas.</summary>
    private void DrawAgain()
    {
        SetMode(StudioMode.Draw);
        SetLayer(ArtLayer.Drawing);
        if (_tool is Tool.Picker or Tool.Eraser)
            SetTool(Tool.Pencil);
    }

    /// <summary>Picks what the canvas changes. Fill has nothing to fill on the erased body, so it gives way to the pencil.</summary>
    private void SetLayer(ArtLayer layer)
    {
        if (layer != ArtLayer.Drawing
            && (PickedMarking == null || !_layerButtons.TryGetValue(layer, out var button) || button.Disabled))
            return;

        if (layer != _layer)
            _lineEnd = null;

        _layer = layer;
        if (layer == ArtLayer.Erase && _tool == Tool.Fill)
            _tool = Tool.Pencil;

        UpdateTools();
        UpdateFacingTools();
    }

    private void SetTool(Tool tool)
    {
        if (_toolButtons[tool].Disabled)
            return;

        _tool = tool;
        SetMode(StudioMode.Draw);
    }

    /// <summary>Sets how many pixels across the pencil, the eraser and the glow draw.</summary>
    private void SetBrush(int size)
    {
        size = Math.Clamp(size, 1, CustomMarkingSketch.MaxBrush);
        _sketch.Brush = size;
        _canvas.Brush = size;
        _brush.Text = Loc.GetString("wg-character-studio-brush-size", ("size", size));
        _smallerBrush.Disabled = size <= 1;
        _largerBrush.Disabled = size >= CustomMarkingSketch.MaxBrush;
    }

    /// <summary>Turns mirror drawing on or off, with a line on the canvas where the mirror stands.</summary>
    private void SetMirror(bool on)
    {
        _sketch.Mirror = on;
        _symmetry.Pressed = on;
        _lineLeft.Visible = on;
        _lineRight.Visible = on;
        UpdateMirror();
    }

    /// <summary>Moves the mirror line in the facing shown by so many half pixels.</summary>
    private void ShiftMirror(int by)
    {
        _lineShift[Facing] += by;
        UpdateMirror();
    }

    /// <summary>Turns side mirroring on or off: drawing on one side view draws on the other too.</summary>
    private void SetSideMirror(bool on)
    {
        _sketch.SideMirror = on;
        _sideMirror.Pressed = on;
    }

    /// <summary>Stands the mirror on the middle of the body in the facing shown, read off its torso, or as far beside it as it was moved.</summary>
    private void UpdateMirror()
    {
        var axis = CustomMarkingSketch.DefaultMirrorAxis + Art.Size - CustomMarkingRules.FrameSize;
        if (_body is { } body
            && _entMan.TryGetComponent(body, out SpriteComponent? sprite)
            && _markings.MirrorAxis((body, sprite), Facing, Art.Size) is { } middle)
            axis = middle;

        // Without a line to see, the flip button turns the art about the body's middle.
        if (_sketch.Mirror)
        {
            var moved = Math.Clamp(axis + _lineShift[Facing], 0, Art.Size * 2 - 2);
            _lineShift[Facing] = moved - axis;
            axis = moved;
        }

        _sketch.MirrorAxis = axis;
        // The side views mirror each other about the middle of the human frame, wherever that is on the canvas.
        _sketch.SideAxis = Art.Size - 1;
        if (_doc.Body is { } rig && rig.Canvas == Art.Size)
            _sketch.SideAxis = rig.FrameX * 2 + CustomMarkingRules.FrameSize - 1;

        _canvas.MirrorAxis = _sketch.Mirror && _mode == StudioMode.Draw ? axis : null;
    }

    private void SetFacing(int facing)
    {
        EndStroke();
        _canvas.Facing = facing;
        _sampler.Facing = facing;
        _canvas.Placement = _sampler.Placement = Placement;
        _canvasHeading.Text = Loc.GetString(FacingNames[facing]);
        _lineEnd = null;
        if (_body is { } body)
            _bodies.SetFacing(body, Directions[facing]);

        FaceOutfitDolls();
        Changed(false);
    }

    /// <summary>The other side view, which is this one seen in a mirror.</summary>
    private static int Opposite(int facing)
    {
        return facing == CustomMarkingArt.East ? CustomMarkingArt.West : CustomMarkingArt.East;
    }

    private void Nudge(int dx, int dy)
    {
        if (OffLoop)
            return;

        if (PickedPart != null && PoseFrame != null)
        {
            var moves = new Vector2i[CustomMarkingRules.Facings];
            moves[Facing] = new Vector2i(dx, dy);
            EditFrame((body, frame) => StudioBody.Pose(body, frame, _pick.Id, moves, _withAttached.Pressed));
            return;
        }

        Change(art =>
        {
            if (_layer == ArtLayer.Erase)
                art.ShiftErase(Facing, dx, dy);
            else
                art.Shift(_frame, Facing, dx, dy);
        });
    }

    private void Flip()
    {
        Change(art =>
        {
            if (_layer == ArtLayer.Erase)
                art.FlipErase(Facing, _sketch.MirrorAxis);
            else
                art.Flip(_frame, Facing, _sketch.MirrorAxis);
        });
    }

    private void CopyToOtherSide()
    {
        Change(art =>
        {
            if (_layer == ArtLayer.Erase)
                art.CopyErase(Facing, Opposite(Facing), true);
            else
            {
                art.CopyFacing(_frame, Facing, Opposite(Facing), false);
                art.Flip(_frame, Opposite(Facing), _sketch.SideAxis);
            }
        });
    }

    private void ClearFacing()
    {
        Change(art =>
        {
            switch (_layer)
            {
                case ArtLayer.Erase:
                    art.ClearErase(Facing);
                    break;
                case ArtLayer.Glow:
                    art.ClearGlow(_frame, Facing);
                    break;
                default:
                    art.Clear(_frame, Facing);
                    break;
            }
        });
    }

    /// <summary>Brings what follows the art up to date with it.</summary>
    private void UpdateDrawing()
    {
        UpdateMirror();
        UpdateSections();
        UpdateErase();
        UpdateTools();
        UpdateFacingTools();
        UpdateFrames();
        UpdateUsedColours();
    }

    /// <summary>Says what each tool does on the layer picked, and how the picked one is used.</summary>
    private void UpdateTools()
    {
        _layerBox.Visible = PickedMarking != null && _layerButtons.Count > 1;
        _brushRow.Visible = _mode == StudioMode.Draw && CanDraw;
        foreach (var (layer, button) in _layerButtons)
        {
            button.Pressed = layer == _layer;
            // A custom body's parts are edited themselves, so it has nothing to erase.
            var tooltip = Loc.GetString($"wg-custom-marking-layer-{layer.ToString().ToLowerInvariant()}-tooltip", ("percent", CustomMarkingErase.MinKeptPercent));
            Allow(button, tooltip, layer == ArtLayer.Erase ? EraseReason : null);
        }

        _canvas.ShowErase = _layer == ArtLayer.Erase;
        _canvas.ShowGlow = _layer == ArtLayer.Glow;
        var name = _layer.ToString().ToLowerInvariant();
        foreach (var (tool, button) in _toolButtons)
        {
            button.Pressed = tool == _tool;
            var reason = NothingPicked
                         ?? (tool == Tool.Fill && _layer == ArtLayer.Erase ? Loc.GetString("wg-custom-marking-tool-fill-erase") : null);
            Allow(button, Loc.GetString($"wg-custom-marking-tool-{tool.ToString().ToLowerInvariant()}", ("layer", name)), reason);
        }

        string hint;
        if (_mode != StudioMode.Draw)
            hint = Loc.GetString($"wg-character-studio-hint-{_mode.ToString().ToLowerInvariant()}{(_mode == StudioMode.Arrange && _allFacings.Pressed ? "-all" : string.Empty)}");
        else if (!CanDraw)
            hint = Loc.GetString("wg-character-studio-hint-pick");
        else
            hint = $"{Loc.GetString($"wg-custom-marking-hint-{_tool.ToString().ToLowerInvariant()}", ("layer", name))} {Loc.GetString("wg-custom-marking-hint-keys")}";

        _toolHint.SetMessage(FormattedMessage.FromUnformatted($"{hint} {Loc.GetString("wg-character-studio-hint-ctrl")}"));
    }

    /// <summary>Why there is nothing to draw on, or null when there is.</summary>
    private string? NothingPicked => CanDraw
        ? null
        : OffLoop ? Loc.GetString("wg-character-studio-reason-off-loop", ("part", PartName(PickedLoop!.Part)))
        : Loc.GetString(PickedMarking != null ? "wg-custom-marking-reason-loading" : "wg-character-studio-reason-pick");

    /// <summary>
    /// Says what the facing buttons change on the layer picked. Glow stays on its pixels, so only the drawing's
    /// buttons move it.
    /// </summary>
    private void UpdateFacingTools()
    {
        var layer = _layer == ArtLayer.Erase ? "erase" : "drawing";
        var reason = NothingPicked ?? (_layer == ArtLayer.Glow ? Loc.GetString("wg-custom-marking-editor-glow-moves") : null);
        foreach (var (button, direction) in _nudges)
        {
            Allow(button, Loc.GetString("wg-custom-marking-editor-nudge", ("layer", layer), ("direction", direction)), reason);
        }

        Allow(_flipButton, Loc.GetString("wg-custom-marking-editor-flip", ("layer", layer)), reason);
        var side = Facing is CustomMarkingArt.East or CustomMarkingArt.West;
        Allow(_mirrorButton, Loc.GetString("wg-custom-marking-editor-mirror", ("layer", layer)),
            reason ?? (side ? null : Loc.GetString("wg-custom-marking-editor-mirror-sides")));
        Allow(_clearButton, Loc.GetString("wg-custom-marking-editor-clear", ("layer", _layer.ToString().ToLowerInvariant())), NothingPicked);
    }

    /// <summary>Offers the colours the layer is drawn in, the most used first, to pick again.</summary>
    private void UpdateUsedColours()
    {
        var counts = new Dictionary<Rgba32, int>();
        for (var frame = 0; frame < Art.Frames; frame++)
        {
            for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
            {
                for (var y = 0; y < Art.Size; y++)
                {
                    for (var x = 0; x < Art.Size; x++)
                    {
                        if (Art.GetPixel(frame, facing, x, y) is { A: > 0 } pixel)
                            counts[pixel] = counts.GetValueOrDefault(pixel) + 1;
                    }
                }
            }
        }

        _noUsedColours.Visible = counts.Count == 0;
        var used = counts.OrderByDescending(pair => pair.Value).Take(MaxUsedColours).Select(pair => pair.Key).ToList();
        if (used.SequenceEqual(_usedColourList))
            return;

        _usedColourList.Clear();
        _usedColourList.AddRange(used);
        _usedColours.RemoveAllChildren();
        foreach (var pixel in used)
        {
            var colour = CustomMarkingArt.ToColor(pixel);
            var tooltip = Loc.GetString("wg-custom-marking-editor-used-colour",
                ("hex", colour.WithAlpha(1f).ToHex()), ("opacity", MathF.Round(pixel.A * 100f / byte.MaxValue)));
            _usedColours.AddChild(Swatch(colour, tooltip, () => SetInk(pixel)));
        }
    }

    /// <summary>The server turned the reach limit on or off while the studio is open.</summary>
    private void OnBodyReachChanged(bool _)
    {
        Changed(false);
    }

    /// <summary>
    /// Keeps drawing a marking to the body shown and the margin around it, and darkens the rest of the canvas, while
    /// the server holds markings to the body. Underwear always is. A part is drawn anywhere: it is the body.
    /// </summary>
    private void UpdateSections()
    {
        var sections = new byte[]?[CustomMarkingRules.Facings];
        var size = Art.Size;
        if (PickedMarking is { } marking && _body is { } body && _entMan.TryGetComponent(body, out SpriteComponent? sprite)
            && (_markings.BodyReach || _markings.IsTrimmed(body, marking.Placement)))
        {
            for (var f = 0; f < sections.Length; f++)
            {
                sections[f] = f > 0 && marking.PlacementAt(f) == marking.Placement
                    ? sections[0]
                    : _markings.GetSections((body, sprite), marking.PlacementAt(f), size);
            }
        }

        _canvas.Sections = sections[Facing];
        foreach (var preview in _frameStrip.Previews)
        {
            SetUpPreview(preview);
        }

        _sketch.Allowed = sections[0] == null
            ? null
            : (facing, x, y) => sections[facing]?[CustomMarkingSections.Index(facing, x, y, size)] != CustomMarkingSections.None;
    }

    /// <summary>
    /// Works out what is erased from the body shown, which the canvas draws it without, and says so when it is more
    /// than a body may lose.
    /// </summary>
    private void UpdateErase()
    {
        var tooMuch = false;
        if (ErasesBody)
        {
            _othersErase.CopyTo(_erase, 0);
            CustomMarkingErase.Add(_erase, Art.Erase);
            if (Art.HasErase()
                && _body is { } body
                && _entMan.TryGetComponent(body, out SpriteComponent? sprite)
                && _markings.GetBodyMask((body, sprite)) is { } bodyMask)
            {
                var covered = Art.Solid();
                CustomMarkingErase.Add(covered, _othersSolid);
                tooMuch = !CustomMarkingErase.LeavesEnough(bodyMask, _erase, covered);
            }
        }

        if (tooMuch == _erasedTooMuch)
            return;

        _erasedTooMuch = tooMuch;
        UpdateErrors();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // The body is read for Alt+click as well as for the picker, so it is kept fresh under the cursor.
        _sampler.Active = _tool == Tool.Picker || _canvas.Hover != null;
        Play(args.DeltaSeconds);
        if (!_released && _profile() is { } character && character != _regularOf)
            FillLayers();

        // The creator is open beside the studio, and the dolls and colours here are the character's.
        if (_character == _dollsOf || _character is not { } now || _dollsOf is not { } before)
            return;

        _dollsOf = now;
        if (now.Species == before.Species && now.Sex == before.Sex && now.LegStance == before.LegStance
            && now.Appearance.MemberwiseEquals(before.Appearance) && now.Genitals.MemberwiseEquals(before.Genitals)
            && now.MarkingGlow.SequenceEqual(before.MarkingGlow) && now.Augments.SequenceEqual(before.Augments)
            && now.AugmentTraitStyles.SequenceEqual(before.AugmentTraitStyles))
            return;

        FillOwnColours();
        RebuildDolls();
    }
}
