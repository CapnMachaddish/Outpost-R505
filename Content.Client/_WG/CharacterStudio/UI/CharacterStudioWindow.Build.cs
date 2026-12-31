using System.Linq;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.GearMounts;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The Build room: under Shape what a part is, what it hangs from and what it goes in front of, or what the whole body is;
// under Abilities what a part can do and the organs in it.
public sealed partial class CharacterStudioWindow
{
    private readonly OptionButton[] _depth = new OptionButton[BodyRigRules.Facings];
    private readonly SpinBox[] _order = new SpinBox[BodyRigRules.Facings];

    private Control _shapePanel = default!;
    private Control _bodyPanel = default!;
    private Control _partPanel = default!;
    private Control _depthPanel = default!;
    private Control _arrangePanel = default!;
    private Control _markingNote = default!;
    private Control _abilityPanel = default!;
    private Control _abilityPart = default!;

    /// <summary>Where the boxes for moving art go in this room.</summary>
    private Control _buildArrange = default!;

    private CheckBox _allFacings = default!;
    private CheckBox _withAttached = default!;

    private LineEdit _bodyName = default!;
    private OptionButton _canvasSize = default!;
    private Control _framePanel = default!;
    private CheckBox _frameSpot = default!;
    private SpinBox _frameX = default!;
    private SpinBox _frameY = default!;
    private Control _bodyFiles = default!;
    private Button _speciesBody = default!;

    private LineEdit _partName = default!;
    private OptionButton _kind = default!;
    private OptionButton _side = default!;
    private OptionButton _attached = default!;
    private OptionButton _tint = default!;
    private Control _tintColourRow = default!;
    private WolfgateColorPicker _tintColour = default!;
    private Control _orderPanel = default!;
    private Button _sameDepth = default!;
    private Control _visorRow = default!;
    private OptionButton _detachGarment = default!;
    private Button _keepPart = default!;

    private CheckBox _holds = default!;
    private Button _placeHeld = default!;
    private CheckBox _moves = default!;
    private CheckBox _wing = default!;
    private OptionButton _mount = default!;
    private Button _placeMount = default!;

    /// <summary>The mount types listed, by the option's id; none for the first.</summary>
    private readonly List<string> _mountTypes = new();

    private Control BuildBuildRoom()
    {
        return Column(BuildShape(), BuildAbilities());
    }

    private Control BuildShape()
    {
        _arrangePanel = BuildArrangePanel();
        _buildArrange = Column();
        _markingNote = Note("wg-studio-marking-shape");
        var fold = MakeFold("shape");
        return _shapePanel = Column(BuildBodyPanel(fold), BuildPartPanel(fold), _markingNote, _buildArrange, BuildDepth(fold), fold);
    }

    /// <summary>What moves along when the art is arranged.</summary>
    private Control BuildArrangePanel()
    {
        _allFacings = ToolCheck("move-all", true, _ => UpdateTools());
        _allFacings.ToolTip = Loc.GetString("wg-character-studio-arrange-all-tooltip");
        _withAttached = ToolCheck("move-attached", true, _ => { });
        _withAttached.ToolTip = Loc.GetString("wg-character-studio-arrange-attached-tooltip");
        return Column(_allFacings, _withAttached);
    }

    private Control BuildBodyPanel(StudioFold fold)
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
        _canvasSize.AddItem(Loc.GetString("wg-studio-canvas-normal", ("size", BodyRigRules.FrameSize)), BodyRigRules.FrameSize);
        _canvasSize.AddItem(Loc.GetString("wg-studio-canvas-large", ("size", BodyRigRules.MaxCanvas)), BodyRigRules.MaxCanvas);
        _canvasSize.OnItemSelected += args => EditBody(body => StudioBody.Resize(body, args.Id));

        const int room = BodyRigRules.MaxCanvas - BodyRigRules.FrameSize;
        _frameX = Number(0, room, value => EditBody(body => StudioBody.MoveFrame(body, value, body.FrameY)));
        _frameY = Number(0, room, value => EditBody(body => StudioBody.MoveFrame(body, body.FrameX, value)));
        _frameX.ToolTip = Loc.GetString("wg-character-studio-frame-x");
        _frameY.ToolTip = Loc.GetString("wg-character-studio-frame-y");
        _frameSpot = new CheckBox { Text = StudioTools.Get("standing-spot").Label };
        _frameSpot.OnToggled += args => PlaceFrame(args.Pressed);
        _framePanel = ToolRow("standing-spot", Column(_frameSpot, Row(Wide(_frameX), Wide(_frameY)), Note("wg-character-studio-frame-note")));

        _speciesBody = ToolButton("species-body", MakeSpecies);
        _bodyFiles = Row(Wide(ToolButton("import-body", ImportBody)), Wide(ToolButton("export-body", ExportBody)));
        fold.Put(_framePanel, _speciesBody, _bodyFiles);
        fold.Count(_framePanel, () => _doc.Body is { } body
            && (body.FrameX, body.FrameY) != ((body.Canvas - BodyRigRules.FrameSize) / 2, body.Canvas - BodyRigRules.FrameSize));
        return _bodyPanel = Column(
            ToolField("body-name", _bodyName),
            ToolField("canvas", _canvasSize),
            Note("wg-character-studio-body-note"));
    }

    private Control BuildPartPanel(StudioFold fold)
    {
        _partName = new LineEdit { IsValid = text => text.Length <= BodyRigRules.MaxNameLength };
        _partName.OnTextEntered += _ => RenamePart();
        _partName.OnFocusExit += _ => RenamePart();

        _kind = Options<BodyRigKind>("wg-character-studio-kind", kind => EditBody(body => StudioBody.SetKind(body, _pick.Id, kind)));
        _kind.ToolTip = Loc.GetString("wg-character-studio-kind-tooltip");
        _side = Options<BodyRigSide>("wg-character-studio-side", side => EditBody(body => StudioBody.SetSide(body, _pick.Id, side)));
        _attached = new OptionButton();
        // The ids start at what hangs from nothing, which is -1 in the body.
        _attached.OnItemSelected += args => AttachPart(args.Id - 1);
        _tint = Options<BodyRigTint>("wg-character-studio-tint", tint => EditPart(part => part.Tint = tint));
        _tint.ToolTip = Loc.GetString("wg-character-studio-tint-tooltip");
        _tintColour = new WolfgateColorPicker(false);
        _tintColour.OnColorChanged += ColourPart;
        _tintColourRow = Field("wg-character-studio-tint-colour", _tintColour);

        _visorRow = BuildVisor(); // WOLFGATE(RaceProtogen): a decoration can be the screen of a visor
        BuildDetach();
        _keepPart = ToolButton("keep-part", KeepPart);
        fold.Put(BuildOrder(), _visorRow, _detachGarment, _keepPart);
        fold.Count(_visorRow, () => PickedPart is { Visor: true });
        return _partPanel = Column(
            ToolField("name", _partName),
            ToolField("kind", _kind),
            ToolField("side", _side),
            ToolField("attached", _attached),
            ToolField("color-from", _tint),
            _tintColourRow);
    }

    /// <summary>What the part goes in front of and behind, in each view.</summary>
    private Control BuildDepth(StudioFold fold)
    {
        var cells = new GridContainer { Columns = 2, HSeparationOverride = 4 };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var facing = f;
            _depth[f] = Options<BodyRigDepth>("wg-character-studio-depth", depth => EditPart(part => part.Depth[facing] = depth));
            _depth[f].ToolTip = Loc.GetString("wg-character-studio-depth-tooltip");
            cells.AddChild(ViewCell(f, _depth[f]));
        }

        fold.Count(_orderPanel, () => PickedPart is { } part && Array.Exists(part.Order, order => order != part.Order[0]));
        return _depthPanel = ToolBlock("depth", cells);
    }

    private Control BuildOrder()
    {
        var cells = new GridContainer { Columns = 2, HSeparationOverride = 4 };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var facing = f;
            _order[f] = Number(0, 255, order => EditPart(part => part.Order[facing] = order));
            _order[f].ToolTip = Loc.GetString("wg-character-studio-order-tooltip");
            cells.AddChild(ViewCell(f, _order[f]));
        }

        _sameDepth = ToolButton("depth-same", () => EditPart(part =>
        {
            Array.Fill(part.Depth, part.Depth[Facing]);
            Array.Fill(part.Order, part.Order[Facing]);
        }));
        _sameDepth.ToolTip = Loc.GetString("wg-character-studio-depth-same-tooltip");
        return _orderPanel = Column(ToolBlock("order", cells), _sameDepth);
    }

    /// <summary>A setting of one view with the view's name in front, two to a row.</summary>
    private static Control ViewCell(int facing, Control control)
    {
        var name = FieldLabel(FacingNames[facing]);
        name.MinWidth = 40;
        var cell = Row(name, Wide(control));
        cell.SetWidth = (RightWidth - 44) / 2;
        return cell;
    }

    private void BuildDetach()
    {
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
            EnterRoom(StudioRoom.Paint);
            AfterEdit();
        };
        ToolRow("to-underwear", _detachGarment);
    }

    private Control BuildAbilities()
    {
        _holds = ToolCheck("holds", false, on => EditBody(body => StudioBody.SetAbility(body, _pick.Id, BodyRigAbility.Holds, on)));
        _placeHeld = ToolButton("place-held", () => PlaceOnPart(BodyRigAnchorSlot.Hand));
        _moves = ToolCheck("moves", false, on => EditBody(body => StudioBody.SetAbility(body, _pick.Id, BodyRigAbility.Moves, on)));
        _wing = ToolCheck("wing", false, on => EditBody(body => StudioBody.SetAbility(body, _pick.Id, BodyRigAbility.Wing, on)));
        _wing.ToolTip = Loc.GetString("wg-character-studio-wing-tooltip");

        _mount = new OptionButton();
        _mountTypes.Add("");
        _mount.AddItem(Loc.GetString("wg-character-studio-mount-none"), 0);
        foreach (var type in _proto.EnumeratePrototypes<WGGearMountPrototype>().OrderBy(type => Loc.GetString(type.Name)))
        {
            _mount.AddItem(Loc.GetString(type.Name), _mountTypes.Count);
            _mountTypes.Add(type.ID);
        }

        _mount.OnItemSelected += args => SetMount(_mountTypes[args.Id]);
        _placeMount = ToolButton("place-gear", () => PlaceOnPart(BodyRigAnchorSlot.Mount));
        _placeMount.ToolTip = Loc.GetString("wg-character-studio-mount-place-tooltip");
        _abilityPart = Column(_holds, _placeHeld, _moves, _wing, ToolField("gear", _mount));

        // Over the organs, whose list may be long.
        var fold = MakeFold("abilities");
        BuildOrganPanel();
        fold.Put(_placeMount, ToolField("organ-search", _organSearch), ToolRow("organ-move", Note("wg-studio-organ-move")));
        fold.Count(_organSearch, () => _organSearch.Text.Length > 0);
        return _abilityPanel = Column(_abilityPart, fold, _organPanel);
    }

    /// <summary>Goes to the item that the picked part holds or carries, on the body as it stands.</summary>
    private void PlaceOnPart(BodyRigAnchorSlot slot)
    {
        var part = _pick.Id;
        LeaveFrame();
        SetMode(StudioMode.Anchors);
        PickAnchor((slot, part));
    }

    /// <summary>Has the canvas move the spot where a human stands, or no longer.</summary>
    private void PlaceFrame(bool on)
    {
        EndStroke();
        _placingFrame = on;
        Changed(false);
    }

    /// <summary>Hangs the picked part from another, or from nothing for -1.</summary>
    private void AttachPart(int parent)
    {
        if (_filling || PickedPart is not { } part || part.Parent == parent || !StudioBody.CanAttach(_doc.Body!, _pick.Id, parent))
            return;

        DropPart(_pick.Id, parent < 0 ? StudioPick.Body : StudioPick.Part(parent), StudioDrop.Onto);
    }

    /// <summary>Lists the parts that the picked one can hang from.</summary>
    private void FillAttached(BodyRigData body, BodyRigPart part)
    {
        _attached.Clear();
        _attached.AddItem(Loc.GetString("wg-character-studio-attached-none"), 0);
        for (var i = 0; i < body.Parts.Count; i++)
        {
            if (i != _pick.Id && (i == part.Parent || StudioBody.CanAttach(body, _pick.Id, i)))
                _attached.AddItem(PartName(i), i + 1);
        }

        _attached.TrySelectId(part.Parent + 1);
    }

    /// <summary>Shows the settings that go with the layer picked.</summary>
    private void FillBuild()
    {
        var body = _doc.Body;
        var part = PickedPart;
        var whole = _pick.Kind == StudioPickKind.Body && body != null;
        var shape = _tabs[StudioRoom.Build] == StudioTab.Shape;
        _shapePanel.Visible = shape;
        _abilityPanel.Visible = !shape;
        _bodyPanel.Visible = _speciesBody.Visible = _bodyFiles.Visible = whole;
        _framePanel.Visible = whole && body!.Canvas > BodyRigRules.FrameSize;
        _frameSpot.Pressed = _placingFrame;
        _markingNote.Visible = PickedMarking != null;
        _partPanel.Visible = _depthPanel.Visible = _orderPanel.Visible = _keepPart.Visible = _abilityPart.Visible = part != null;
        _visorRow.Visible = part != null && SpeciesVisor != null;
        _placeMount.Visible = _placeHeld.Visible = false;
        _detachGarment.Visible = part != null && _cfg.GetCVar(CustomMarkingCVars.Enabled) && _doc.CanDetachGarment(_pick.Id);
        var room = false;
        for (var i = 1; i < _detachGarment.ItemCount; i++)
        {
            var fits = HasRoom((CustomMarkingPlacement) _detachGarment.GetItemId(i));
            _detachGarment.SetItemDisabled(i, !fits);
            room |= fits;
        }

        _detachGarment.Disabled = !room;
        if (body == null)
            return;

        FillBody(body);
        if (part != null)
            FillPart(body, part);
    }
}