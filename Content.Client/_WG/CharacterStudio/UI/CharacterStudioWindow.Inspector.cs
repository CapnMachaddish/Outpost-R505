using System.Numerics;
using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.GearMounts;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.Underwear;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._WG.CharacterStudio.UI;

// The inspector: what the picked layer is, and the anchor being placed.
public sealed partial class CharacterStudioWindow
{
    /// <summary>Where exported art goes, under the game's own user data folder.</summary>
    private static readonly ResPath ExportFolder = new("/CharacterStudio");

    private readonly List<(BodyRigAnchorSlot Slot, int Part)> _anchorChoices = new();
    private readonly OptionButton[] _depth = new OptionButton[BodyRigRules.Facings];
    private readonly SpinBox[] _order = new SpinBox[BodyRigRules.Facings];
    private (BodyRigAnchorSlot Slot, int Part) _pickedAnchor = (BodyRigAnchorSlot.Hair, -1);
    private bool _busy;

    private Control _speciesPanel = default!;
    private Control _bodyPanel = default!;
    private Control _partPanel = default!;
    private Control _markingPanel = default!;
    private Control _anchorPanel = default!;
    private Control _arrangePanel = default!;
    private CheckBox _allFacings = default!;
    private CheckBox _withAttached = default!;
    private BoxContainer _tasks = default!;

    private LineEdit _bodyName = default!;
    private OptionButton _canvasSize = default!;
    private Control _framePanel = default!;
    private SpinBox _frameX = default!;
    private SpinBox _frameY = default!;

    private LineEdit _partName = default!;
    private OptionButton _kind = default!;
    private OptionButton _side = default!;
    private Label _attached = default!;
    private CheckBox _holds = default!;
    private CheckBox _moves = default!;
    private CheckBox _wing = default!;
    private OptionButton _tint = default!;
    private Control _tintColourRow = default!;
    private WolfgateColorPicker _tintColour = default!;
    private OptionButton _mount = default!;
    private Button _placeMount = default!;
    private Button _keepPart = default!;
    private OptionButton _detachGarment = default!;

    /// <summary>The mount types listed, by the option's id; none for the first.</summary>
    private readonly List<string> _mountTypes = new();

    private OptionButton _anchorSlot = default!;
    private CheckBox _anchorHidden = default!;
    private CheckBox _anchorHides = default!;
    private Control _anchorHideRow = default!;
    private Control _anchorSightRow = default!;
    private OptionButton _anchorSight = default!;
    private CheckBox _anchorFlips = default!;

    /// <summary>How large the item is drawn, by percent as the option's id; with its label, for what can't be scaled.</summary>
    private OptionButton _anchorScale = default!;

    private Control _anchorScaleRow = default!;

    /// <summary>Body part that carries a manual garment or anatomy anchor.</summary>
    private Control _anchorCarrier = default!;
    private Button _fitGarment = default!;
    private Control _anatomy = default!;

    private OptionButton _anchorPart = default!;
    private OptionButton _anchorView = default!;
    private OptionButton _anchorDraw = default!;
    private Button _anchorOwn = default!;

    /// <summary>Where anatomy goes by itself on the body as it is.</summary>
    private readonly Dictionary<BodyRigAnchorSlot, BodyRigAnchor> _ownPlaces = new();
    private SpinBox _anchorX = default!;
    private SpinBox _anchorY = default!;
    private SpinBox _anchorTurn = default!;
    private Button _anchorReset = default!;
    private RichTextLabel _anchorNote = default!;

    /// <summary>The item turned last, how its anchor was left, and where it belongs but for rounding.</summary>
    private ((BodyRigAnchorSlot, int) Anchor, int Facing, Vector2i Left, Vector2 Exact)? _turned;

    private Button _anchorMirror = default!;

    private LineEdit _markingName = default!;
    private OptionButton _placement = default!;
    private Label _placementSummary = default!;
    private Button _placementSides = default!;
    private GridContainer _placementCells = default!;
    private readonly OptionButton[] _placementAt = new OptionButton[CustomMarkingRules.Facings];
    private Button _largeCanvas = default!;
    /// <summary>The opacity slider of the marking panel and that of the part panel, as a control can have one parent.</summary>
    private Fader _markingFade = default!;

    private Fader _partFade = default!;

    /// <summary>The least share of its opacity a layer can be faded to at once, in percent.</summary>
    private const int MinFade = 5;

    private const int FullFade = 100;

    private sealed record Fader(Slider Slider, Label Value, Control Row);

    /// <summary>
    /// The layer being faded and the run of edits that fades it, which fades from where the run began. Any other edit
    /// ends the run, and the next fade starts from what that left.
    /// </summary>
    private StudioPick _fadePick;

    private int _fadeRun;

    /// <summary>The share picked for the layer and not in the document yet, in percent.</summary>
    private int? _dueFade;

    /// <summary>How long a control dragged about waits before its edit is taken, as each one redraws the body.</summary>
    private static readonly TimeSpan EditDelay = TimeSpan.FromMilliseconds(60);

    /// <summary>How soon after a colour another one belongs to the same step.</summary>
    private static readonly TimeSpan ColourRun = TimeSpan.FromSeconds(1);

    /// <summary>The colour picked for the part and not in the document yet.</summary>
    private int? _dueColour;

    /// <summary>The part last coloured, when, and the number of its step.</summary>
    private StudioPick? _coloured;

    private TimeSpan _colouredAt;
    private int _colourRun;

    private const int RightAngle = 90;

    /// <summary>The most degrees that can be entered to either side.</summary>
    private const int MaxTurn = 360;

    private (BodyRigAnchorSlot Slot, int Part)? PickedAnchor =>
        _mode == StudioMode.Anchors && _anchorChoices.Contains(_pickedAnchor) ? _pickedAnchor : null;

    private Control BuildRight()
    {
        _speciesPanel = Column(
            Heading("wg-character-studio-inspector-body"),
            Note("wg-character-studio-species-note"),
            TextButton("wg-character-studio-make-custom", MakeCustom));
        _bodyPanel = BuildBodyPanel();
        _partPanel = BuildPartPanel();
        _markingPanel = BuildMarkingPanel();
        _anchorPanel = BuildAnchorPanel();
        _clothingPanel = BuildClothingPanel();
        _arrangePanel = BuildArrangePanel();
        _organPanel = BuildOrganPanel();
        var panels = Column(BuildPosePanel(), _organPanel, _arrangePanel, _clothingPanel, _anchorPanel, _speciesPanel, _bodyPanel, _partPanel, BuildCarryPanel(), _markingPanel);
        panels.HorizontalExpand = true;
        panels.Margin = new Thickness(0, 0, 8, 0);
        var inspector = Card(new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { panels },
        });
        inspector.VerticalExpand = true;
        _inspector = inspector;

        _coloursCard = Card(BuildColours());
        var right = Column(_coloursCard, inspector);
        if (!_statsBeside)
            right.AddChild(_statsCard);

        if (!_movementBeside)
            right.AddChild(_movementPanel);

        right.SeparationOverride = 6;
        right.SetWidth = RightWidth;
        return right;
    }

    /// <summary>What moves along when the art is arranged.</summary>
    private Control BuildArrangePanel()
    {
        _allFacings = Check("wg-character-studio-arrange-all", "wg-character-studio-arrange-all-tooltip", true, _ => UpdateTools());
        _withAttached = Check("wg-character-studio-arrange-attached", "wg-character-studio-arrange-attached-tooltip", true, _ => { });
        return Column(Heading("wg-character-studio-mode-arrange"), _allFacings, _withAttached);
    }

    private Control BuildBodyPanel()
    {
        _bodyName = new LineEdit { IsValid = text => text.Length <= BodyRigRules.MaxNameLength };
        _bodyName.OnTextChanged += args =>
        {
            _doc.BodyName = args.Text;
            ScheduleDraft();
            FillTopBar();
        };
        // The list shows the name too, once it is finished.
        _bodyName.OnFocusExit += _ => Changed(false);

        _canvasSize = new OptionButton();
        _canvasSize.AddItem(Loc.GetString("wg-character-studio-canvas-size", ("size", BodyRigRules.FrameSize)), BodyRigRules.FrameSize);
        _canvasSize.AddItem(Loc.GetString("wg-character-studio-canvas-size", ("size", BodyRigRules.MaxCanvas)), BodyRigRules.MaxCanvas);
        _canvasSize.OnItemSelected += args => EditBody(body => StudioBody.Resize(body, args.Id));

        _frameX = Number(0, BodyRigRules.MaxCanvas - BodyRigRules.FrameSize, value => EditBody(body => StudioBody.MoveFrame(body, value, body.FrameY)));
        _frameY = Number(0, BodyRigRules.MaxCanvas - BodyRigRules.FrameSize, value => EditBody(body => StudioBody.MoveFrame(body, body.FrameX, value)));
        _framePanel = Column(
            Field("wg-character-studio-frame-x", _frameX),
            Field("wg-character-studio-frame-y", _frameY),
            Note("wg-character-studio-frame-note"));

        _tasks = Column();
        return Column(
            Heading("wg-character-studio-inspector-body"),
            Field("wg-character-studio-name", _bodyName),
            Field("wg-character-studio-canvas", _canvasSize),
            _framePanel,
            Heading("wg-character-studio-tasks"),
            _tasks,
            Note("wg-character-studio-body-note"),
            Row(TextButton("wg-character-studio-make-species", MakeSpecies),
                TextButton("wg-character-studio-body-import", ImportBody),
                TextButton("wg-character-studio-body-export", ExportBody)));
    }

    private Control BuildPartPanel()
    {
        _partName = new LineEdit { IsValid = text => text.Length <= BodyRigRules.MaxNameLength };
        _partName.OnTextEntered += _ => RenamePart();
        _partName.OnFocusExit += _ => RenamePart();

        _kind = Options<BodyRigKind>("wg-character-studio-kind", kind => EditBody(body => StudioBody.SetKind(body, _pick.Id, kind)));
        _kind.ToolTip = Loc.GetString("wg-character-studio-kind-tooltip");
        _side = Options<BodyRigSide>("wg-character-studio-side", side => EditBody(body => StudioBody.SetSide(body, _pick.Id, side)));
        _attached = new Label { ClipText = true, ToolTip = Loc.GetString("wg-character-studio-attached-tooltip") };
        _holds = Check("wg-character-studio-holds", "wg-character-studio-holds-tooltip", false,
            on => EditBody(body => StudioBody.SetAbility(body, _pick.Id, BodyRigAbility.Holds, on)));
        _moves = Check("wg-character-studio-moves", "wg-character-studio-moves-tooltip", false,
            on => EditBody(body => StudioBody.SetAbility(body, _pick.Id, BodyRigAbility.Moves, on)));
        _wing = Check("wg-character-studio-wing", "wg-character-studio-wing-tooltip", false,
            on => EditBody(body => StudioBody.SetAbility(body, _pick.Id, BodyRigAbility.Wing, on)));
        _tint = Options<BodyRigTint>("wg-character-studio-tint", tint => EditPart(part => part.Tint = tint));
        _tint.ToolTip = Loc.GetString("wg-character-studio-tint-tooltip");
        _tintColour = new WolfgateColorPicker(false);
        _tintColour.OnColorChanged += ColourPart;
        _tintColourRow = Field("wg-character-studio-tint-colour", _tintColour);

        _mount = new OptionButton { HorizontalExpand = true };
        _mountTypes.Add("");
        _mount.AddItem(Loc.GetString("wg-character-studio-mount-none"), 0);
        foreach (var type in _proto.EnumeratePrototypes<WGGearMountPrototype>().OrderBy(type => Loc.GetString(type.Name)))
        {
            _mount.AddItem(Loc.GetString(type.Name), _mountTypes.Count);
            _mountTypes.Add(type.ID);
        }

        _mount.OnItemSelected += args => SetMount(_mountTypes[args.Id]);
        _placeMount = TextButton("wg-character-studio-mount-place", () =>
        {
            var part = _pick.Id;
            LeaveFrame();
            SetMode(StudioMode.Anchors);
            PickAnchor((BodyRigAnchorSlot.Mount, part));
        });
        _placeMount.ToolTip = Loc.GetString("wg-character-studio-mount-place-tooltip");

        // One row of four cells, a facing each: where the part draws there and in what order.
        var cells = new GridContainer { Columns = BodyRigRules.Facings, HSeparationOverride = 4 };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var facing = f;
            _depth[f] = Options<BodyRigDepth>("wg-character-studio-depth", depth => EditPart(part => part.Depth[facing] = depth));
            _depth[f].HorizontalExpand = true;
            _depth[f].ToolTip = Loc.GetString("wg-character-studio-depth-tooltip");
            _order[f] = Number(0, 255, order => EditPart(part => part.Order[facing] = order));
            _order[f].ToolTip = Loc.GetString("wg-character-studio-order-tooltip");
            var name = FieldLabel(FacingNames[f]);
            name.ClipText = true;
            name.Align = Label.AlignMode.Center;
            var cell = Column(name, _depth[f], _order[f]);
            cell.HorizontalExpand = true;
            cell.SetWidth = (RightWidth - 60) / BodyRigRules.Facings;
            cell.SeparationOverride = 1;
            cells.AddChild(cell);
        }

        _detachGarment = new OptionButton { ToolTip = Loc.GetString("wg-underwear-detach-tip") };
        _detachGarment.AddItem(Loc.GetString("wg-underwear-detach"), 0);
        foreach (var placement in new[] { CustomMarkingPlacement.UndergarmentTop, CustomMarkingPlacement.UndergarmentBottom, CustomMarkingPlacement.UndergarmentSocks })
            _detachGarment.AddItem(Loc.GetString(CustomMarkingPlacementNames.Name(placement)), (int) placement);
        _detachGarment.OnItemSelected += args =>
        {
            _detachGarment.SelectId(0);
            if (args.Id == 0 || PickedPart == null || !HasRoom((CustomMarkingPlacement) args.Id))
                return;

            EndStroke();
            if (_doc.DetachGarment(_pick.Id, (CustomMarkingPlacement) args.Id, _slot) is not { } key)
                return;

            _hidden.Clear();
            _pick = StudioPick.Marking(key);
            _layer = ArtLayer.Drawing;
            AfterEdit();
        };
        _keepPart = TextButton("wg-character-studio-part-keep", KeepPart);
        var left = Column(
            Field("wg-character-studio-kind", _kind),
            Field("wg-character-studio-side", _side),
            Field("wg-character-studio-attached", _attached),
            _holds,
            _moves,
            _wing,
            Field("wg-character-studio-tint", _tint),
            _tintColourRow,
            Row(FieldLabel("wg-character-studio-mount"), _mount, _placeMount),
            BuildVisor()); // WOLFGATE(RaceProtogen): a decoration can be the screen of a visor
        // Few bodies need these, so they are put away until asked for.
        cells.Visible = false;
        var advanced = new Button
        {
            Text = Loc.GetString("wg-character-studio-advanced"),
            ToolTip = Loc.GetString("wg-character-studio-advanced-tooltip"),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        var same = TextButton("wg-character-studio-depth-same", () => EditPart(part =>
        {
            Array.Fill(part.Depth, part.Depth[Facing]);
            Array.Fill(part.Order, part.Order[Facing]);
        }));
        same.ToolTip = Loc.GetString("wg-character-studio-depth-same-tooltip");
        same.Visible = false;
        advanced.OnToggled += args => cells.Visible = same.Visible = args.Pressed;
        var clothing = TextButton("wg-character-studio-clothing-open", () =>
        {
            LeaveFrame();
            SetMode(StudioMode.Clothing);
        });
        clothing.ToolTip = Loc.GetString("wg-character-studio-mode-clothing-tooltip");
        _partFade = MakeFader("PartFade", "wg-character-studio-part-fade-tooltip");
        return Column(
            Heading("wg-character-studio-inspector-part"),
            Field("wg-character-studio-name", _partName),
            left,
            _partFade.Row,
            Row(clothing, advanced, same),
            cells,
            _detachGarment,
            Row(TextButton("wg-character-studio-import", Import), TextButton("wg-character-studio-export", Export), _keepPart));
    }

    private Control BuildAnchorPanel()
    {
        _anchorSlot = new OptionButton();
        _anchorSlot.OnItemSelected += args => PickAnchor(_anchorChoices[args.Id]);
        _anchorHidden = Check("wg-character-studio-anchor-hidden", "wg-character-studio-anchor-hidden-tooltip", false,
            on => EditAnchor(anchor => anchor.Hidden = on));
        _anchorHides = Check("wg-character-studio-anchor-hides", "wg-character-studio-anchor-hides-tooltip", false,
            on => EditAnchor(anchor => anchor.Hides[Facing] = on));
        _anchorSight = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-sight-tooltip") };
        foreach (var sight in new[] { "standing", "hidden", "shown" })
        {
            _anchorSight.AddItem(Loc.GetString($"wg-character-studio-anchor-sight-{sight}"), _anchorSight.ItemCount);
        }

        _anchorSight.OnItemSelected += args => SetSight(args.Id);
        _anchorSightRow = Field("wg-character-studio-anchor-sight", _anchorSight);
        _anchorHideRow = Row(_anchorHides, _anchorHidden);
        _anchorFlips = Check("wg-character-studio-anchor-flips", "wg-character-studio-anchor-flips-tooltip", false,
            on => Repivot(anchor => anchor.Flips[Facing] = on));
        _anchorScale = new OptionButton();
        _anchorScale.OnItemSelected += args => ScaleAnchor(args.Id);
        _anchorScaleRow = Field("wg-character-studio-anchor-scale", _anchorScale);
        _anchorTurn = Number(-MaxTurn, MaxTurn, TurnAnchor);
        _anchorTurn.HorizontalExpand = true;
        _anchorTurn.ToolTip = Loc.GetString("wg-character-studio-anchor-turn-tooltip");
        _anchorReset = TextButton("wg-character-studio-anchor-reset", () =>
        {
            bool IsPicked(BodyRigAnchor anchor) => (anchor.Slot, anchor.Part) == _pickedAnchor && anchor.Kind == KindFor(_pickedAnchor.Slot);
            if (PoseFrame != null)
                EditFrame((_, frame) => frame.Anchors.RemoveAll(IsPicked));
            else if (KindFor(_pickedAnchor.Slot) != BodyRigItemKind.Any)
                EditBody(body => body.Anchors.RemoveAll(IsPicked));
        });
        _anchorReset.ToolTip = Loc.GetString("wg-character-studio-anchor-reset-tooltip");
        _anchorNote = Note("wg-character-studio-anchor-note");
        _anchorX = Number(-BodyRigRules.MaxCanvas, BodyRigRules.MaxCanvas, value => EditAnchor(anchor => anchor.X[Facing] = value));
        _anchorY = Number(-BodyRigRules.MaxCanvas, BodyRigRules.MaxCanvas, value => EditAnchor(anchor => anchor.Y[Facing] = value));
        var same = TextButton("wg-character-studio-anchor-same", () => EditAnchor(anchor =>
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                anchor.CopyFacing(Facing, f, false);
            }
        }));
        same.ToolTip = Loc.GetString("wg-character-studio-anchor-same-tooltip");
        _anchorMirror = TextButton("wg-character-studio-anchor-mirror", () => EditAnchor(anchor =>
            anchor.CopyFacing(CustomMarkingArt.East, CustomMarkingArt.West, true, _doc.Body!.FrameX * 2 + BodyRigRules.FrameSize)));
        _anchorMirror.ToolTip = Loc.GetString("wg-character-studio-anchor-mirror-tooltip");

        _anchorPart = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-part-tooltip") };
        _anchorPart.OnItemSelected += args => EditAnchor(anchor => anchor.Part = args.Id);
        _anchorView = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-view-tooltip") };
        foreach (var view in new[] { "own", "south", "north", "east", "west" })
        {
            _anchorView.AddItem(Loc.GetString($"wg-character-studio-anchor-view-{view}"), _anchorView.ItemCount);
        }

        _anchorView.OnItemSelected += args => Repivot(anchor => anchor.View[Facing] = args.Id);
        _anchorDraw = Options<BodyRigDraw>("wg-character-studio-anchor-draw", draw => EditAnchor(anchor => anchor.Draw = draw));
        _anchorDraw.ToolTip = Loc.GetString("wg-character-studio-anchor-draw-tooltip");
        _anchorOwn = TextButton("wg-character-studio-anchor-own", () =>
            EditBody(body => body.Anchors.RemoveAll(anchor => anchor.Slot == _pickedAnchor.Slot)));
        _anchorOwn.ToolTip = Loc.GetString("wg-character-studio-anchor-own-tooltip");
        _anchorCarrier = Field("wg-character-studio-anchor-part", _anchorPart);
        _fitGarment = TextButton("wg-underwear-manual", ToggleGarmentFit);
        var fit = BuildFitPanel();
        _anatomy = Column(
            Field("wg-character-studio-anchor-draw", _anchorDraw),
            _anchorOwn);

        return Column(
            Heading("wg-character-studio-inspector-anchors"),
            Field("wg-character-studio-anchor", _anchorSlot),
            BuildKindRow(),
            _fitGarment,
            _anchorCarrier,
            Field("wg-character-studio-anchor-x", _anchorX),
            Field("wg-character-studio-anchor-y", _anchorY),
            Row(
                FieldLabel("wg-character-studio-anchor-turn"),
                TurnButton("wg-character-studio-anchor-turn-left", -RightAngle),
                _anchorTurn,
                TurnButton("wg-character-studio-anchor-turn-right", RightAngle)),
            _anchorFlips,
            _anchorScaleRow,
            _anchorHideRow,
            _anchorSightRow,
            fit,
            Warning("wg-character-studio-anchor-rules"),
            _anatomy,
            Row(same, _anchorMirror, _anchorReset),
            _anchorNote);
    }

    private Button TurnButton(string loc, int degrees)
    {
        var button = TextButton(loc, () => TurnAnchor(_anchorTurn.Value + degrees));
        button.ToolTip = Loc.GetString($"{loc}-tooltip");
        return button;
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
        _placementSummary = new Label { ClipText = true, StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } };

        // One cell a facing, put away until asked for.
        _placementSides = new Button
        {
            Text = Loc.GetString("wg-custom-marking-editor-sides"),
            ToolTip = Loc.GetString("wg-custom-marking-editor-sides-tooltip"),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        _placementSides.OnToggled += args => _placementCells.Visible = args.Pressed;
        _placementCells = new GridContainer { Columns = 2, HSeparationOverride = 4, Visible = false };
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
            cell.SetWidth = (RightWidth - 60) / 2;
            _placementCells.AddChild(cell);
        }

        _largeCanvas = new Button
        {
            Text = Loc.GetString("wg-custom-marking-editor-canvas-large"),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        _largeCanvas.OnToggled += args => SetCanvas(args.Pressed ? CustomMarkingRules.LargeFrameSize : CustomMarkingRules.FrameSize);
        _markingFade = MakeFader("MarkingFade", "wg-character-studio-marking-fade-tooltip");
        return Column(
            Heading("wg-character-studio-inspector-marking"),
            Field("wg-character-studio-name", _markingName),
            Field("wg-custom-marking-editor-placement", _placement),
            _placementSummary,
            _placementSides,
            _placementCells,
            _largeCanvas,
            _markingFade.Row,
            _frames,
            Row(TextButton("wg-character-studio-import", Import), TextButton("wg-character-studio-export", Export)));
    }

    private void FillInspector()
    {
        var body = _doc.Body;
        var placing = _mode is StudioMode.Clothing or StudioMode.Anchors or StudioMode.Organs;
        _organPanel.Visible = _mode == StudioMode.Organs;
        _clothingPanel.Visible = _mode == StudioMode.Clothing;
        _arrangePanel.Visible = _mode == StudioMode.Arrange;
        _withAttached.Visible = PickedPart != null;
        _coloursCard.Visible = _mode is not (StudioMode.Clothing or StudioMode.Organs);
        _anchorPanel.Visible = _mode == StudioMode.Anchors;
        _speciesPanel.Visible = _pick.Kind == StudioPickKind.Body && body == null && !placing;
        _bodyPanel.Visible = _pick.Kind == StudioPickKind.Body && body != null && !placing;
        _partPanel.Visible = PickedPart != null && !placing;
        _detachGarment.Visible = _partPanel.Visible && PoseFrame == null && _cfg.GetCVar(CustomMarkingCVars.Enabled)
                                 && _doc.CanDetachGarment(_pick.Id);
        var room = false;
        for (var i = 1; i < _detachGarment.ItemCount; i++)
        {
            var fits = HasRoom((CustomMarkingPlacement) _detachGarment.GetItemId(i));
            _detachGarment.SetItemDisabled(i, !fits);
            room |= fits;
        }

        _detachGarment.Disabled = !room;
        _markingPanel.Visible = PickedMarking != null && !placing;

        FillAnchors();
        if (body != null)
        {
            FillBody(body);
            FillClothing(body);
            if (PickedPart is { } part)
                FillPart(body, part);
        }

        if (PickedMarking is { } marking)
            FillMarking(marking);
    }

    private void FillBody(BodyRigData body)
    {
        _bodyName.Text = _doc.BodyName;
        _canvasSize.SelectId(body.Canvas);
        var large = _canvasSize.GetIdx(BodyRigRules.MaxCanvas);
        _canvasSize.SetItemDisabled(large, _bodies.Limits.MaxCanvas < BodyRigRules.MaxCanvas);
        _framePanel.Visible = body.Canvas > BodyRigRules.FrameSize;
        _frameX.OverrideValue(body.FrameX);
        _frameY.OverrideValue(body.FrameY);
    }

    private void FillPart(BodyRigData body, BodyRigPart part)
    {
        _partName.Text = part.Name;
        _kind.SelectId((int) part.Kind);
        _side.SelectId((int) part.Side);
        _attached.Text = part.Parent < 0 ? Loc.GetString("wg-character-studio-attached-none") : PartName(part.Parent);
        _tint.SelectId((int) part.Tint);
        FillFade(_partFade);
        _tintColourRow.Visible = part.Tint == BodyRigTint.Custom;
        _tintColour.Color = BodyRigRules.FromColour(part.Colour);
        FillAbility(body, part, _holds, BodyRigAbility.Holds, _bodies.Limits.MaxHolders);
        FillAbility(body, part, _moves, BodyRigAbility.Moves, _bodies.Limits.MaxMovers);
        _wing.Pressed = BodyRigRules.Can(part, BodyRigAbility.Wing);
        FillMount(body, part);
        FillVisor(part); // WOLFGATE(RaceProtogen)
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            _depth[f].SelectId((int) part.Depth[f]);
            _order[f].OverrideValue(part.Order[f]);
        }
    }

    /// <summary>
    /// Gives the picked part a colour of its own. One dragged about changes on every move of the mouse, and each change
    /// redraws the body, so only the last of some moves is taken.
    /// </summary>
    private void ColourPart(Color colour)
    {
        if (PickedPart is not { Tint: BodyRigTint.Custom })
            return;

        var waits = _dueColour != null;
        _dueColour = BodyRigRules.ToColour(colour);
        if (!waits)
            Timer.Spawn(EditDelay, FlushColour, _closed.Token);
    }

    /// <summary>Takes the colour that waits, if one does. Colours picked shortly after one another are one step.</summary>
    private void FlushColour()
    {
        if (_dueColour is not { } colour)
            return;

        _dueColour = null;
        if (PickedPart is not { Tint: BodyRigTint.Custom } part || part.Colour == colour)
            return;

        var now = _timing.RealTime;
        if (_coloured != _pick || now - _colouredAt > ColourRun)
            _colourRun = _doc.NewRun();

        (_coloured, _colouredAt) = (_pick, now);
        EndStroke();
        _doc.EditBody(body => body.Parts[_pick.Id].Colour = colour, _colourRun);
        AfterEdit();
    }

    /// <summary>An ability a part's kind always has, can't have or has no room for is greyed, with why.</summary>
    private static void FillAbility(BodyRigData body, BodyRigPart part, CheckBox box, BodyRigAbility ability, int max)
    {
        var can = BodyRigRules.Can(part, ability);
        box.Pressed = can;
        var key = ability.ToString().ToLowerInvariant();
        string? reason = null;
        if ((BodyRigRules.Innate(part.Kind) & ability) != 0)
            reason = Loc.GetString($"wg-character-studio-reason-always-{key}");
        else if (!BodyRigRules.TakesAbilities(part.Kind))
            reason = Loc.GetString("wg-character-studio-reason-kind");
        else if (!can && (ability == BodyRigAbility.Holds ? BodyRigRules.CountHolders(body) : BodyRigRules.Count(body, ability)) >= max)
            reason = Loc.GetString($"wg-character-studio-reason-max-{key}", ("max", max));

        Allow(box, Loc.GetString($"wg-character-studio-{key}-tooltip"), reason);
    }

    /// <summary>Gives the picked part a gear mount of a type, or none.</summary>
    public void SetMount(string type)
    {
        EditBody(body => StudioBody.SetMount(body, _pick.Id, type));
    }

    /// <summary>The part's gear mount. Another can't be given once the body has all it may.</summary>
    private void FillMount(BodyRigData body, BodyRigPart part)
    {
        var known = _mountTypes.IndexOf(part.Mount);
        _mount.SelectId(Math.Max(0, known));
        _placeMount.Visible = known > 0 && BodyRigRules.TakesAnchor(part, BodyRigAnchorSlot.Mount);
        var max = Math.Min(BodyRigRules.MaxMountsCap, _bodies.Limits.MaxMounts);
        var full = part.Mount.Length == 0 && BodyRigRules.CountMounts(body) >= max;
        _mount.Disabled = full;
        _mount.ToolTip = full ? Loc.GetString("wg-character-studio-reason-max-mounts", ("max", max))
            : _proto.TryIndex<WGGearMountPrototype>(part.Mount, out var type) ? Loc.GetString(type.Description)
            : Loc.GetString("wg-character-studio-mount-tooltip");
    }

    /// <summary>
    /// What can be anchored: the rigid slots and the character's anatomy, then each part's held item and gear mount.
    /// In a loop's frame, those on the parts it plays on.
    /// </summary>
    private List<(BodyRigAnchorSlot Slot, int Part)> AnchorChoices(BodyRigData body)
    {
        var choices = new List<(BodyRigAnchorSlot Slot, int Part)>();
        foreach (var slot in Enum.GetValues<BodyRigAnchorSlot>())
        {
            if (!BodyRigRules.IsPartAnchor(slot)
                && (!BodyRigRules.IsAnatomy(slot) || BodyRigAnatomy.DefaultPart(body, slot) >= 0 && _samples.Has(_dolls[0], slot)))
                choices.Add((slot, -1));
        }

        for (var i = 0; i < body.Parts.Count; i++)
        {
            foreach (var slot in new[] { BodyRigAnchorSlot.Hand, BodyRigAnchorSlot.Mount })
            {
                if (BodyRigRules.TakesAnchor(body.Parts[i], slot))
                    choices.Add((slot, i));
            }
        }

        if (PoseFrame != null && PickedLoop is { } loop)
            choices.RemoveAll(choice => !BodyRigLoops.Carries(body, loop, choice.Slot, choice.Part));

        return choices;
    }

    /// <summary>Lists what can be anchored.</summary>
    private void FillAnchors()
    {
        _anchorChoices.Clear();
        _anchorSlot.Clear();
        _ownPlaces.Clear();
        if (_doc.Body is not { } body)
            return;

        foreach (var (slot, part) in AnchorChoices(body))
        {
            var name = $"wg-character-studio-anchor-{slot.ToString().ToLowerInvariant()}";
            _anchorSlot.AddItem(part < 0 ? Loc.GetString(name) : Loc.GetString(name, ("part", PartName(part))), _anchorChoices.Count);
            _anchorChoices.Add((slot, part));
        }

        if (_anchorChoices.Count == 0)
            return;

        if (!_anchorChoices.Contains(_pickedAnchor))
            _pickedAnchor = _anchorChoices[0];

        _anchorSlot.SelectId(_anchorChoices.IndexOf(_pickedAnchor));
        var standing = StandingAnchor(body, _pickedAnchor.Slot, _pickedAnchor.Part);
        var kind = KindFor(_pickedAnchor.Slot);
        var anchor = PoseFrame is { } frame ? frame.AnchorFor(_pickedAnchor.Slot, _pickedAnchor.Part, kind) : standing;
        var shown = BodyRigRules.MustShow(_pickedAnchor.Slot);
        var last = shown && Enumerable.Range(0, BodyRigRules.Facings)
            .All(f => f == Facing || anchor?.Hides[f] == true || standing?.Hides[f] == true && anchor?.Shows[f] != true);
        _anchorHidden.Pressed = anchor?.Hidden == true && !shown;
        _anchorHides.Pressed = anchor?.Hides[Facing] ?? false;
        var reason = Loc.GetString("wg-character-studio-reason-must-show");
        Allow(_anchorHidden, Loc.GetString("wg-character-studio-anchor-hidden-tooltip"), shown ? reason : null);
        Allow(_anchorHides, Loc.GetString("wg-character-studio-anchor-hides-tooltip"), last && !_anchorHides.Pressed ? reason : null);
        _anchorHideRow.Visible = PoseFrame == null;
        _anchorSightRow.Visible = PoseFrame != null;
        _anchorSight.SelectId(anchor?.Hides[Facing] == true ? SightHidden : anchor?.Shows[Facing] == true ? SightShown : 0);
        _anchorSight.SetItemDisabled(_anchorSight.GetIdx(SightHidden), last);
        _anchorX.OverrideValue(anchor?.X[Facing] ?? 0);
        _anchorY.OverrideValue(anchor?.Y[Facing] ?? 0);
        var turn = anchor?.Turn[Facing] ?? 0;
        _anchorTurn.OverrideValue(turn > 180 ? turn - 360 : turn);
        _anchorFlips.Pressed = anchor?.Flips[Facing] ?? false;
        FillScale(standing);
        FillAnatomy(body, standing);
        FillFit(body, standing, anchor);
        _anchorReset.Visible = PoseFrame != null || kind != BodyRigItemKind.Any;
        _anchorReset.Disabled = anchor?.Kind != kind;
        _anchorReset.ToolTip = Loc.GetString(PoseFrame != null ? "wg-character-studio-anchor-reset-tooltip" : "wg-character-studio-anchor-reset-kind-tooltip");
        _anchorNote.SetMessage(Loc.GetString(PoseFrame != null ? "wg-character-studio-anchor-note-frame" : "wg-character-studio-anchor-note"));
        _fitGarment.Visible = BodyRigRules.IsUnderwear(_pickedAnchor.Slot) && PoseFrame == null;
        if (_fitGarment.Visible)
        {
            _fitGarment.Text = Loc.GetString(standing == null ? "wg-underwear-manual" : "wg-underwear-auto");
            _anchorNote.SetMessage(Loc.GetString(standing == null ? "wg-underwear-auto-note" : "wg-underwear-manual-note"));
        }
    }

    /// <summary>What a frame does to whether the picked item is seen in the facing shown, in the list; 0 is nothing.</summary>
    private const int SightHidden = 1;

    private const int SightShown = 2;

    private void SetSight(int sight)
    {
        EditAnchor(anchor =>
        {
            anchor.Hides[Facing] = sight == SightHidden;
            anchor.Shows[Facing] = sight == SightShown;
        });
    }

    /// <summary>Dropping the override also drops frame offsets that belong to that fit.</summary>
    private void ToggleGarmentFit()
    {
        var slot = _pickedAnchor.Slot;
        if (_doc.Body == null || PoseFrame != null || !BodyRigRules.IsUnderwear(slot))
            return;

        EditBody(body =>
        {
            if (body.Anchors.RemoveAll(a => a.Slot == slot) == 0)
            {
                var fit = StudioBody.Anchor(body, slot, -1);
                if (slot != BodyRigAnchorSlot.Socks && fit.Part >= 0)
                {
                    // Start at the region, without inheriting the anatomy's hidden facings.
                    var region = BodyRigAnatomy.AnchorOf(body, BodyRigRules.GarmentRegion(body, slot));
                    for (var f = 0; f < BodyRigRules.Facings; f++)
                    {
                        fit.X[f] = region.X[f];
                        fit.Y[f] = region.Y[f];
                        fit.Turn[f] = region.Turn[f];
                        fit.Flips[f] = region.Flips[f];
                    }
                }
                return;
            }

            foreach (var animation in body.Animations)
            {
                foreach (var frame in animation.Frames)
                    frame.Anchors.RemoveAll(a => a.Slot == slot);
            }
        });
    }

    private void FillScale(BodyRigAnchor? standing)
    {
        var slot = _pickedAnchor.Slot;
        _anchorScaleRow.Visible = BodyRigRules.CanScale(slot);
        if (!_anchorScaleRow.Visible)
            return;

        _anchorScale.Clear();
        for (var scale = BodyRigRules.MinScaleOf(slot); scale <= BodyRigRules.MaxScale; scale += BodyRigRules.ScaleStep)
        {
            _anchorScale.AddItem(Loc.GetString("wg-character-studio-anchor-scale-value", ("percent", scale)), scale);
        }

        _anchorScale.SelectId(standing?.Scale ?? BodyRigRules.FullScale);
        var tooltip = Loc.GetString("wg-character-studio-anchor-scale-tooltip");
        if (BodyRigRules.CanHoldWeapon(slot))
            tooltip += "\n" + Loc.GetString("wg-character-studio-anchor-scale-must-show");

        Allow(_anchorScale, tooltip, PoseFrame != null ? Loc.GetString("wg-character-studio-reason-scale-standing") : null);
    }

    private void FillAnatomy(BodyRigData body, BodyRigAnchor? standing)
    {
        _anatomy.Visible = BodyRigRules.IsAnatomy(_pickedAnchor.Slot);
        _anchorCarrier.Visible = _anatomy.Visible || BodyRigRules.IsUnderwear(_pickedAnchor.Slot) && standing != null;
        if (!_anchorCarrier.Visible || standing == null)
            return;

        _anchorPart.Clear();
        for (var i = 0; i < body.Parts.Count; i++)
        {
            _anchorPart.AddItem(PartName(i), i);
        }

        if (standing.Part >= 0 && standing.Part < body.Parts.Count)
            _anchorPart.SelectId(standing.Part);

        _anchorDraw.SelectId((int) standing.Draw);
        // A frame moves it, but the part it is on stays the same.
        _anchorPart.Disabled = PoseFrame != null;
        _anchorDraw.Disabled = PoseFrame != null;
        _anchorOwn.Visible = PoseFrame == null;
        _anchorOwn.Disabled = body.GetAnchor(_pickedAnchor.Slot) == null;
    }

    private void PickAnchor((BodyRigAnchorSlot, int) anchor)
    {
        _pickedAnchor = anchor;
        FillAnchors();
        FollowGarment();
    }

    /// <summary>Runs an edit of the picked anchor, as the body stands or in the frame picked.</summary>
    private void EditAnchor(Action<BodyRigAnchor> edit)
    {
        if (_anchorChoices.Contains(_pickedAnchor))
            EditAnchor(_pickedAnchor, (_, anchor) => edit(anchor));
    }

    /// <summary>Runs an edit of an anchor, which the body or its frame gets with its first one.</summary>
    private void EditAnchor((BodyRigAnchorSlot Slot, int Part) edited, Action<BodyRigData, BodyRigAnchor> edit)
    {
        EditBody(body =>
        {
            var frame = PoseFrame == null ? null : FramesOf(body)![_pose];
            // A held item has nowhere to be moved from in a frame without one.
            if (frame != null && (edited.Slot == BodyRigAnchorSlot.Hand || BodyRigRules.IsUnderwear(edited.Slot)))
                StudioBody.Anchor(body, edited.Slot, edited.Part);
            var kind = KindFor(edited.Slot);
            var changed = frame == null
                ? StudioBody.Anchor(body, edited.Slot, edited.Part, kind)
                : StudioBody.FrameAnchor(frame, edited.Slot, edited.Part, kind);
            edit(body, changed);
            // The boxes take the largest canvas, which this body's may not be.
            changed.Clamp(body.Canvas);
            if (BodyRigRules.MustShow(edited.Slot))
                KeepShown(body, changed, frame == null);

            frame?.Anchors.RemoveAll(anchor => anchor.IsEmpty);
        });
    }

    /// <summary>Keeps an item that must be seen by the body, and seen from some side, as the game shows it.</summary>
    private static void KeepShown(BodyRigData body, BodyRigAnchor anchor, bool standing)
    {
        if (anchor.Hidden)
            anchor.Hidden = false;

        // A frame's moves come on top of others, so they are only limited where they are drawn.
        for (var f = 0; standing && f < BodyRigRules.Facings; f++)
        {
            (anchor.X[f], anchor.Y[f]) = BodyRigRules.Reach(body, new Vector2i(anchor.X[f], anchor.Y[f]));
        }
    }

    private void MoveAnchor((BodyRigAnchorSlot Slot, int Part) moved, Vector2i by)
    {
        EditAnchor(moved, (_, anchor) =>
        {
            var own = Uncarried(moved, by);
            anchor.X[Facing] += (int) MathF.Round(own.X);
            anchor.Y[Facing] += (int) MathF.Round(own.Y);
        });
    }

    /// <summary>A move on the canvas as an item's anchor has it, before the frame shown turns what is on its part.</summary>
    private Vector2 Uncarried((BodyRigAnchorSlot Slot, int Part) item, Vector2 by)
    {
        if (_doc.Body is not { } body || PoseFrame is not { } frame)
            return by;

        return BodyRigPose.Turned(by, -BodyRigCarry.Of(body, frame, BodyRigPose.Carrier(body, item.Slot, item.Part), Facing).Turn);
    }

    /// <summary>Runs an edit of how the picked item is flipped or seen, with the middle of its art left where it was.</summary>
    private void Repivot(Action<BodyRigAnchor> edit)
    {
        if (!_anchorChoices.Contains(_pickedAnchor) || _doc.Body is not { } shown)
            return;

        var (slot, part) = _pickedAnchor;
        var before = PlaceOf(shown, slot, part);
        if (before.Box.IsSet)
        {
            // Its box holds it by what shows of it.
            EditAnchor(edit);
            return;
        }

        var standing = PoseFrame == null ? 0 : StandingAnchor(shown, slot, part)?.View[Facing] ?? 0;
        EditAnchor(_pickedAnchor, (body, anchor) =>
        {
            var after = before;
            after.Flip ^= anchor.Flips[Facing];
            edit(anchor);
            after.Flip ^= anchor.Flips[Facing];
            after.View = anchor.View[Facing] != 0 ? anchor.View[Facing] : standing;
            var by = Uncarried(_pickedAnchor, FromMiddle(body, slot, part, before) - FromMiddle(body, slot, part, after));
            anchor.X[Facing] += (int) MathF.Round(by.X);
            anchor.Y[Facing] += (int) MathF.Round(by.Y);
        });
    }

    /// <summary>Turns the picked item to so many degrees, about the middle of its art as far as whole pixels allow.</summary>
    private void TurnAnchor(int degrees)
    {
        if (!_anchorChoices.Contains(_pickedAnchor) || _doc.Body is not { } shown)
            return;

        var before = PlaceOf(shown, _pickedAnchor.Slot, _pickedAnchor.Part);
        if (before.Box.IsSet || before.Level == BodyRigLevel.Level)
        {
            EditAnchor(anchor => anchor.Turn[Facing] = BodyRigAnchor.CleanTurn(degrees));
            return;
        }

        EditAnchor(_pickedAnchor, (body, anchor) =>
        {
            var at = new Vector2i(anchor.X[Facing], anchor.Y[Facing]);
            // Going on from the rounded place would walk the item off with each turn.
            var exact = _turned is { } last && last.Anchor == _pickedAnchor && last.Facing == Facing && last.Left == at
                ? last.Exact
                : (Vector2) at;
            var after = before;
            after.Turn += degrees - anchor.Turn[Facing];
            exact += Uncarried(_pickedAnchor, FromMiddle(body, _pickedAnchor.Slot, _pickedAnchor.Part, before) - FromMiddle(body, _pickedAnchor.Slot, _pickedAnchor.Part, after));
            anchor.Turn[Facing] = BodyRigAnchor.CleanTurn(degrees);
            anchor.X[Facing] = (int) MathF.Round(exact.X);
            anchor.Y[Facing] = (int) MathF.Round(exact.Y);
            anchor.Clamp(body.Canvas);
            _turned = (_pickedAnchor, Facing, new Vector2i(anchor.X[Facing], anchor.Y[Facing]), exact);
        });
    }

    /// <summary>Draws the picked item at a size in every facing, with the middle of its art left where it was.</summary>
    private void ScaleAnchor(int scale)
    {
        if (!_anchorChoices.Contains(_pickedAnchor) || PoseFrame != null || !BodyRigRules.IsScale(_pickedAnchor.Slot, scale))
            return;

        var (slot, part) = _pickedAnchor;
        // Picking the size it has would push an empty undo step and add an anchor that changes nothing.
        if ((_doc.Body?.AnchorFor(slot, part, KindFor(slot))?.Scale ?? BodyRigRules.FullScale) == scale)
            return;

        EditAnchor(_pickedAnchor, (body, anchor) =>
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                var place = new BodyRigPlace();
                place.Add(anchor, f);
                if (anchor.Boxes[f].IsSet)
                    continue;

                var middle = _samples.Get(slot, part >= 0 ? body.Parts[part] : null, f, KindFor(slot)).Middle
                             - new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2;
                // Each size's shift is rounded from full size, so going back to a size puts the item back where it was.
                var by = Shift(place, middle, scale) - Shift(place, middle, anchor.Scale);
                anchor.X[f] += by.X;
                anchor.Y[f] += by.Y;
            }

            anchor.Scale = scale;
        });
    }

    /// <summary>How far an item at a size is moved from where it is at full size, so its middle stays put.</summary>
    private static Vector2i Shift(BodyRigPlace place, Vector2 middle, int scale)
    {
        var full = place;
        full.Scale = 0;
        var at = place;
        at.Scale = scale;
        var by = full.Put(middle) - at.Put(middle);
        return new Vector2i((int) MathF.Round(by.X), (int) MathF.Round(by.Y));
    }

    private void FillMarking(StudioMarking marking)
    {
        _markingName.Text = marking.Name;
        _placement.SelectId((int) marking.Placement);
        var key = CustomMarkingPlacementNames.Name(marking.Placement);
        var hint = Loc.GetString(key + "-hint");
        if (UnderwearSlots.Of(marking.Placement) != UnderwearSlot.None)
            hint += "\n" + Loc.GetString("wg-custom-marking-editor-trim");
        else if (_markings.BodyReach)
            hint += "\n" + Loc.GetString("wg-custom-marking-editor-reach", ("margin", CustomMarkingSections.Margin));

        // Underwear is a garment, on every side alike.
        _placementSides.Visible = CustomMarkingSides.CanVary(marking.Placement);
        if (marking.Sides != 0)
            _placementSides.Pressed = true;

        _placementCells.Visible = _placementSides.Visible && _placementSides.Pressed;
        for (var f = 0; f < _placementAt.Length && _placementSides.Visible; f++)
        {
            _placementAt[f].SelectId((int) marking.PlacementAt(f));
        }

        _placementSummary.Text = Loc.GetString(marking.Sides == 0 ? key + "-short" : "wg-custom-marking-editor-sides-short");
        _placementSummary.ToolTip = hint;
        _placement.ToolTip = hint;

        // New art may take a 64 custom body's whole canvas; a saved marking's art keeps the size it was saved with.
        var large = marking.Art?.Size == CustomMarkingRules.LargeFrameSize;
        _largeCanvas.Pressed = large;
        _largeCanvas.Visible = marking.Art != null && (large || _doc.Body?.Canvas == CustomMarkingRules.LargeFrameSize);
        Allow(_largeCanvas, Loc.GetString("wg-custom-marking-editor-canvas-large-tooltip"),
            marking.Entry != null || marking.Worn != null ? Loc.GetString("wg-character-studio-reason-canvas")
            : _doc.Body?.Canvas != CustomMarkingRules.LargeFrameSize ? Loc.GetString("wg-character-studio-reason-frame")
            : null);

        FillFade(_markingFade);
    }

    private Fader MakeFader(string name, string tooltip)
    {
        var slider = new Slider
        {
            Name = name,
            MinValue = MinFade,
            MaxValue = FullFade,
            Value = FullFade,
            MinWidth = 90,
            VerticalAlignment = VAlignment.Center,
        };
        var value = new Label { MinWidth = 40, Align = Label.AlignMode.Right, Text = FadeText(FullFade) };
        var row = Field("wg-character-studio-marking-fade", Row(slider, value));
        slider.HorizontalExpand = true;
        row.ToolTip = Loc.GetString(tooltip);
        var fader = new Fader(slider, value, row);
        slider.OnValueChanged += _ => Fade(fader);
        return fader;
    }

    /// <summary>Whether the picked layer has art to fade here: any part, or a marking whose art has arrived.</summary>
    private bool CanFade => PickedPart != null || PickedMarking?.Art != null;

    /// <summary>Shows how opaque the picked layer is, unless it is still being faded and the slider says so already.</summary>
    private void FillFade(Fader fader)
    {
        fader.Row.Visible = CanFade;
        if (!CanFade || _fadePick == _pick && _doc.BeforeRun(_fadeRun) != null)
            return;

        _fadeRun = 0;
        _dueFade = null;
        var percent = Percent(AlphaOf(_doc.Body, _doc.Markings));
        fader.Slider.Value = percent;
        fader.Value.Text = FadeText(percent);
    }

    /// <summary>The opacity of the picked layer's most opaque pixel in a state of the document; 0 when it draws nothing.</summary>
    private byte AlphaOf(BodyRigData? body, IReadOnlyList<StudioMarking> markings)
    {
        return PickedPart != null
            ? StudioBody.Opacity(body!, _pick.Id)
            : CustomMarkingArt.MaxAlpha(markings.First(marking => marking.Key == _pick.Id).Art!.Pixels);
    }

    private static int Percent(byte alpha)
    {
        return (int) MathF.Round(alpha * 100f / byte.MaxValue);
    }

    private static string FadeText(int percent)
    {
        return Loc.GetString("ui-options-value-percent", ("value", percent / 100f));
    }

    /// <summary>Fades the picked layer as its slider moves; only the last of some moves is taken.</summary>
    private void Fade(Fader fader)
    {
        if (_filling)
            return;

        var percent = (int) MathF.Round(fader.Slider.Value);
        fader.Value.Text = FadeText(percent);
        var waits = _dueFade != null;
        _dueFade = percent;
        if (!waits)
            Timer.Spawn(EditDelay, FlushFade, _closed.Token);
    }

    /// <summary>
    /// Takes the opacity that waits, if one does: the layer's art from when the fading began, scaled so its most opaque
    /// pixel has it, so fading can be undone by the slider too.
    /// </summary>
    private void FlushFade()
    {
        if (_dueFade is not { } percent)
            return;

        _dueFade = null;
        EndStroke();
        if (!CanFade)
            return;

        var going = _fadePick == _pick && _doc.BeforeRun(_fadeRun) != null;
        var (body, markings) = going ? _doc.BeforeRun(_fadeRun)!.Value : (_doc.Body, _doc.Markings);
        var alpha = AlphaOf(body, markings);
        var same = alpha == 0 || percent == Percent(alpha);
        if (!going)
        {
            if (same)
                return;

            (_fadePick, _fadeRun) = (_pick, _doc.NewRun());
        }

        var scale = same ? 1f : percent * byte.MaxValue / (100f * alpha);
        if (PickedPart != null)
        {
            _doc.EditBody(edited => StudioBody.Fade(edited, body!, _pick.Id, scale), _fadeRun);
        }
        else
        {
            var before = markings.First(marking => marking.Key == _pick.Id);
            _doc.EditMarking(_pick.Id, marking => marking with { Art = same ? before.Art : before.Art!.Faded(scale), Hash = same ? before.Hash : null }, _fadeRun);
        }

        AfterEdit();
    }

    /// <summary>
    /// Moves new art between a 32 canvas and a 64 custom body's: 32 art goes into the body's human frame, and 64
    /// art keeps what lies in that frame.
    /// </summary>
    private void SetCanvas(int size)
    {
        if (_doc.Body is not { } body || PickedMarking?.Art is not { } art || art.Size == size)
            return;

        var (left, top) = size > art.Size ? (body.FrameX, body.FrameY) : (-body.FrameX, -body.FrameY);
        StopPlaying();
        EditMarking(marking => marking with { Art = art.Resized(size, left, top), Hash = null });
    }

    private void RenamePart()
    {
        var name = BodyRigRules.CleanName(_partName.Text);
        if (PickedPart is { } part && part.Name != name)
            EditPart(edited => edited.Name = name);
    }

    private void RenameMarking()
    {
        var name = CustomMarkingRules.CleanName(_markingName.Text);
        if (PickedMarking is { } marking && marking.Name != name)
            EditMarking(edited => edited with { Name = name });
    }

    #region Files

    /// <summary>Replaces the picked layer's art with a PNG: a sheet of the four facings for a part, or a marking's.</summary>
    private async void Import()
    {
        if (_busy || !CanDraw)
            return;

        _busy = true;
        var target = (_pick, _pose, _motion, _doc.BodyKey);
        try
        {
            await using var file = await _dialog.OpenFile(new FileDialogFilters(new FileDialogFilters.Group("png")));
            if (file == null || Disposed || _closed.IsCancellationRequested)
                return;

            // The studio goes on while a file is picked, and what was to get the art may not be picked any more.
            if (target != (_pick, _pose, _motion, _doc.BodyKey))
            {
                SetStatus(Loc.GetString("wg-character-studio-error-import-moved"), true);
                return;
            }

            var canvas = _doc.Body?.Canvas ?? CustomMarkingRules.FrameSize;
            if (PickedPart != null)
            {
                var side = canvas * 2;
                var png = file.Length <= BodyRigCodec.MaxBytes ? file.CopyToArray() : null;
                if (png != null && BodyRigCodec.FromPng(png, canvas, BodyRigPixels.Read) is { } pixels)
                    ImportPart(pixels);
                else
                    SetStatus(Loc.GetString("wg-character-studio-error-import", ("size", side)), true);
            }
            else if (PickedMarking is { } picked)
            {
                var png = file.Length <= CustomMarkingPng.MaxFileBytesFor(CustomMarkingRules.LargeFrameSize) ? file.CopyToArray() : null;
                if (png != null && CustomMarkingPng.Read(png, Math.Min(canvas, CustomMarkingPng.CanvasOf(png))) is { } art)
                {
                    // A saved marking's art keeps the size it was saved with.
                    if ((picked.Entry != null || picked.Worn != null) && art.Size != Art.Size)
                        SetStatus(Loc.GetString("wg-character-studio-reason-canvas"), true);
                    else
                        EditMarking(marking => marking with { Art = art, Hash = null });
                }
                else
                {
                    var needsLargeBody = png != null && CustomMarkingPng.NeedsLargeBody(png, canvas);
                    SetStatus(Loc.GetString(needsLargeBody ? "wg-custom-marking-error-import-large" : "wg-custom-marking-error-import"), true);
                }
            }
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.character_studio").Error($"Importing art failed: {e}");
            SetStatus(Loc.GetString("wg-character-studio-error-read"), true);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Gives the picked part other art, in the frame picked only or as it stands.</summary>
    private void ImportPart(byte[] pixels)
    {
        if (OffLoop)
            SetStatus(NothingPicked!, true);
        else if (PoseFrame != null)
            EditFrame((_, frame) => frame.Ensure(_pick.Id).Pixels = pixels);
        else
            EditPart(part => part.Pixels = pixels);
    }

    /// <summary>Writes the picked layer's art to the user data folder.</summary>
    private void Export()
    {
        if (!CanDraw)
            return;

        EndStroke();
        if (PickedMarking is { } marking)
            WriteFile(MarkingName(marking), "png", Art.ToPng, "wg-character-studio-error-export");
        else
            WriteFile($"{_doc.BodyName} - {PartName(_pick.Id)}", "png",
                () => BodyRigCodec.ToPng(ShownBody!.Parts[_pick.Id].Pixels, ShownBody.Canvas), "wg-character-studio-error-export");
    }

    /// <summary>A name keeping only characters every file system accepts.</summary>
    private static string Clean(string name)
    {
        var clean = new string(name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').ToArray()).Trim();
        return clean.Length == 0 ? "art" : clean;
    }

    #endregion
}
