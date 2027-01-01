using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The Dress room: under Items where hats, bags and held items sit, under Clothes what each limb is dressed as, and under both
// the outfit that is tried on.
public sealed partial class CharacterStudioWindow
{
    private Control _anchorPanel = default!;
    private RichTextLabel _itemNote = default!;
    private StudioNames _anchorSlot = default!;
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

    private CheckBox _fitGarment = default!;
    private Control _anatomy = default!;
    private StudioNames _anchorPart = default!;
    private OptionButton _anchorView = default!;
    private OptionButton _anchorDraw = default!;
    private Button _anchorOwn = default!;
    private SpinBox _anchorX = default!;
    private SpinBox _anchorY = default!;
    private SpinBox _anchorTurn = default!;
    private Button _anchorReset = default!;
    private Button _anchorMirror = default!;
    private RichTextLabel _anchorNote = default!;

    private Control _kindRow = default!;
    private OptionButton _anchorKindPick = default!;
    private OptionButton _anchorOrder = default!;
    private Control _anchorOrderRow = default!;
    private StudioNames _anchorBeside = default!;
    private Control _anchorBesideRow = default!;
    private Control _anchorViewRow = default!;
    private OptionButton _anchorLevel = default!;
    private Control _anchorLevelRow = default!;
    private CheckBox _anchorBoxed = default!;
    private Control _boxRows = default!;
    private SpinBox _boxLeft = default!;
    private SpinBox _boxTop = default!;
    private SpinBox _boxWidth = default!;
    private SpinBox _boxHeight = default!;
    private OptionButton _boxHold = default!;
    private OptionButton _boxStretch = default!;
    private Control _boxPlace = default!;
    private Control _rootRows = default!;
    private CheckBox _rootFound = default!;
    private Control _rootAt = default!;
    private SpinBox _rootX = default!;
    private SpinBox _rootY = default!;

    /// <summary>The outfit's id in the menu while some of it was taken off, which no other has.</summary>
    private const int CustomOutfit = 10000;

    /// <summary>The clothes that can be taken off the dolls, one by one.</summary>
    private StudioFold _garmentFold = default!;

    private readonly Dictionary<string, CheckBox> _slotBoxes = new();

    private Control BuildDressRoom()
    {
        var items = MakeFold("items");
        items.When = () => _mode == StudioMode.Anchors;
        var clothes = MakeFold("clothes");
        clothes.When = () => _mode == StudioMode.Clothing;
        _itemNote = new RichTextLabel { HorizontalExpand = true };
        return Column(_itemNote, BuildAnchorPanel(items), BuildClothingPanel(clothes), BuildOutfit(), items, clothes);
    }

    private Control BuildAnchorPanel(StudioFold fold)
    {
        _anchorSlot = new StudioNames();
        _anchorSlot.OnItemSelected += args => PickAnchor(_anchorChoices[args.Id]);
        _anchorX = Number(-BodyRigRules.MaxCanvas, BodyRigRules.MaxCanvas, value => EditAnchor(anchor => anchor.X[Facing] = value));
        _anchorY = Number(-BodyRigRules.MaxCanvas, BodyRigRules.MaxCanvas, value => EditAnchor(anchor => anchor.Y[Facing] = value));
        _anchorX.ToolTip = Loc.GetString("wg-character-studio-anchor-x-tooltip");
        _anchorY.ToolTip = Loc.GetString("wg-character-studio-anchor-y-tooltip");
        _anchorTurn = Number(-MaxTurn, MaxTurn, TurnAnchor);
        _anchorTurn.ToolTip = Loc.GetString("wg-character-studio-anchor-turn-tooltip");
        _anchorFlips = ToolCheck("item-flip", false, on => Repivot(anchor => anchor.Flips[Facing] = on));
        _anchorFlips.ToolTip = Loc.GetString("wg-character-studio-anchor-flips-tooltip");

        _anchorOrder = Options<BodyRigOrder>("wg-character-studio-anchor-order", SetOrder);
        _anchorOrder.ToolTip = Loc.GetString("wg-character-studio-anchor-order-tooltip");
        _anchorBeside = new StudioNames { ToolTip = Loc.GetString("wg-character-studio-anchor-beside-tooltip") };
        _anchorBeside.OnItemSelected += args => EditAnchor(anchor => anchor.Beside[Facing] = args.Id);
        _anchorOrderRow = ToolField("item-behind", _anchorOrder);
        _anchorBesideRow = Field("wg-character-studio-anchor-beside", _anchorBeside);

        var same = ToolButton("item-all-views", () => EditAnchor(anchor =>
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                anchor.CopyFacing(Facing, f, false);
            }
        }));
        same.ToolTip = Loc.GetString("wg-character-studio-anchor-same-tooltip");
        _anchorMirror = ToolButton("item-mirror", () => EditAnchor(anchor =>
            anchor.CopyFacing(CustomMarkingArt.East, CustomMarkingArt.West, true, _doc.Body!.FrameX * 2 + BodyRigRules.FrameSize)));
        _anchorMirror.ToolTip = Loc.GetString("wg-character-studio-anchor-mirror-tooltip");
        _anchorReset = ToolButton("item-reset", ResetAnchor);
        _anchorNote = Note("wg-character-studio-anchor-note");
        BuildItemMore(fold);
        return _anchorPanel = Column(
            ToolField("item", _anchorSlot),
            ToolField("item-position", Row(Wide(_anchorX), Wide(_anchorY))),
            ToolField("item-angle", Row(
                TurnButton("wg-character-studio-anchor-turn-left", -RightAngle),
                Wide(_anchorTurn),
                TurnButton("wg-character-studio-anchor-turn-right", RightAngle))),
            _anchorFlips,
            _anchorOrderRow,
            _anchorBesideRow,
            Row(Wide(same), Wide(_anchorReset)),
            _anchorMirror,
            _anchorNote);
    }

    /// <summary>What few items need: a place for one kind, a size, a box, whether they show, and what carries them.</summary>
    private void BuildItemMore(StudioFold fold)
    {
        _anchorKindPick = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-kind-tooltip") };
        _anchorKindPick.OnItemSelected += args => PickKind((BodyRigItemKind) args.Id);
        _anchorScale = new OptionButton();
        _anchorScale.OnItemSelected += args => ScaleAnchor(args.Id);

        _anchorHides = Check("wg-character-studio-anchor-hides", "wg-character-studio-anchor-hides-tooltip", false,
            on => EditAnchor(anchor => anchor.Hides[Facing] = on));
        _anchorHidden = Check("wg-character-studio-anchor-hidden", "wg-character-studio-anchor-hidden-tooltip", false,
            on => EditAnchor(anchor => anchor.Hidden = on));
        _anchorHideRow = ToolField("item-hide", Row(_anchorHides, _anchorHidden));
        _anchorSight = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-sight-tooltip") };
        foreach (var sight in new[] { "standing", "hidden", "shown" })
        {
            _anchorSight.AddItem(Loc.GetString($"wg-character-studio-anchor-sight-{sight}"), _anchorSight.ItemCount);
        }

        _anchorSight.OnItemSelected += args => SetSight(args.Id);
        _anchorSightRow = ToolField("item-sight", _anchorSight);

        _anchorView = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-view-tooltip") };
        foreach (var view in new[] { "own", "south", "north", "east", "west" })
        {
            _anchorView.AddItem(Loc.GetString($"wg-character-studio-anchor-view-{view}"), _anchorView.ItemCount);
        }

        _anchorView.OnItemSelected += args => Repivot(anchor => anchor.View[Facing] = args.Id);
        _anchorLevel = Options<BodyRigLevel>("wg-character-studio-anchor-level", level => EditAnchor(anchor => anchor.Levels[Facing] = level));
        _anchorLevel.ToolTip = Loc.GetString("wg-character-studio-anchor-level-tooltip");
        _anchorBoxed = ToolCheck("item-box", false, SetBoxed);
        _anchorBoxed.ToolTip = Loc.GetString("wg-character-studio-anchor-box-tooltip");

        _anchorPart = new StudioNames { ToolTip = Loc.GetString("wg-character-studio-anchor-part-tooltip") };
        _anchorPart.OnItemSelected += args => EditAnchor(anchor => anchor.Part = args.Id);
        _fitGarment = ToolCheck("item-fit", false, _ => ToggleGarmentFit());
        _anchorDraw = Options<BodyRigDraw>("wg-character-studio-anchor-draw", draw => EditAnchor(anchor => anchor.Draw = draw));
        _anchorDraw.ToolTip = Loc.GetString("wg-character-studio-anchor-draw-tooltip");
        _anchorOwn = ToolButton("item-own", () =>
            EditBody(body => body.Anchors.RemoveAll(anchor => anchor.Slot == _pickedAnchor.Slot)));
        _anchorOwn.ToolTip = Loc.GetString("wg-character-studio-anchor-own-tooltip");

        fold.Put(
            _kindRow = ToolField("item-kind", _anchorKindPick),
            _anchorScaleRow = ToolField("item-size", _anchorScale),
            _anchorHideRow,
            _anchorSightRow,
            Warning("wg-character-studio-anchor-rules"),
            _anchorViewRow = ToolField("item-view", _anchorView),
            _anchorLevelRow = ToolField("item-level", _anchorLevel),
            _anchorBoxed,
            BuildBoxRows(),
            _fitGarment,
            _anchorCarrier = ToolField("item-carrier", _anchorPart),
            _anatomy = Column(ToolField("item-draw", _anchorDraw), _anchorOwn));

        fold.Count(_kindRow, () => KindFor(_pickedAnchor.Slot) != BodyRigItemKind.Any);
        fold.Count(_anchorScaleRow, () => _anchorScale.SelectedId != BodyRigRules.FullScale);
        fold.Count(_anchorHideRow, () => _anchorHides.Pressed || _anchorHidden.Pressed);
        fold.Count(_anchorSightRow, () => _anchorSight.SelectedId != 0);
        fold.Count(_anchorViewRow, () => _anchorView.SelectedId != 0);
        fold.Count(_anchorLevelRow, () => _anchorLevel.SelectedId != 0);
        fold.Count(_anchorBoxed, () => _anchorBoxed.Pressed);
        fold.Count(_fitGarment, () => _fitGarment.Pressed);
        fold.Count(_anatomy, () => _anchorOwn is { Visible: true, Disabled: false });
    }

    /// <summary>The box that an item is kept in, and where a cloak in it is split.</summary>
    private Control BuildBoxRows()
    {
        _boxLeft = Number(0, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Left = value }));
        _boxTop = Number(0, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Top = value }));
        _boxWidth = Number(1, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Width = value }));
        _boxHeight = Number(1, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Height = value }));
        _boxHold = Options<BodyRigHold>("wg-character-studio-box-hold", hold => EditBox(box => box with { Hold = hold }));
        _boxHold.ToolTip = Loc.GetString("wg-character-studio-box-hold-tooltip");
        _boxStretch = Options<BodyRigStretch>("wg-character-studio-box-stretch", stretch => EditBox(box => box with { Stretch = stretch }));
        _boxStretch.ToolTip = Loc.GetString("wg-character-studio-box-stretch-tooltip");

        var numbers = new GridContainer { Columns = 2, HSeparationOverride = 4 };
        foreach (var (name, box) in new[] { ("left", _boxLeft), ("top", _boxTop), ("width", _boxWidth), ("height", _boxHeight) })
        {
            var label = FieldName($"wg-character-studio-box-{name}");
            label.MinWidth = 44;
            var cell = Row(label, Wide(box));
            cell.SetWidth = (RightWidth - 44) / 2;
            numbers.AddChild(cell);
        }

        _boxPlace = Column(ToolBlock("item-box-place", numbers), ToolField("item-hold", _boxHold));
        _rootFound = Check("wg-character-studio-root-find", "wg-character-studio-root-find-tooltip", true, SetRootFound);
        _rootX = Number(0, BodyRigRules.MaxCanvas - 1, value => EditBox(box => box with { RootX = value }));
        _rootY = Number(0, BodyRigRules.MaxCanvas - 1, value => EditBox(box => box with { RootY = value }));
        _rootAt = Column(
            Field("wg-character-studio-root-x", _rootX),
            Field("wg-character-studio-root-y", _rootY));
        _rootRows = ToolRow("item-tail", Column(_rootFound, _rootAt));
        return _boxRows = Column(ToolField("item-stretch", _boxStretch), _boxPlace, _rootRows);
    }

    private Button TurnButton(string loc, int degrees)
    {
        var button = TextButton(loc, () => TurnAnchor(_anchorTurn.Value + degrees));
        button.ToolTip = Loc.GetString($"{loc}-tooltip");
        return button;
    }

    /// <summary>What the dolls wear: an outfit, and which of its garments.</summary>
    private Control BuildOutfit()
    {
        _outfit = new OptionButton();
        _outfits.Add(null);
        _outfit.AddItem(Loc.GetString("wg-character-studio-outfit-none"), 0);
        _outfits.Add(null);
        _outfit.AddItem(Loc.GetString("wg-character-studio-outfit-plain"), PlainOutfit);
        foreach (var job in _proto.EnumeratePrototypes<JobPrototype>()
                     .Where(j => j.SetPreference && j.JobEntity == null && j.JobPreviewEntity == null && j.StartingGear != null)
                     .OrderBy(j => j.LocalizedName))
        {
            _outfit.AddItem(job.LocalizedName, _outfits.Count);
            _outfits.Add(job);
        }

        // The rooms that show clothes start with some on.
        _outfit.SelectId(PlainOutfit);
        _outfit.OnItemSelected += args =>
        {
            // What is worn already stays as it was changed.
            if (args.Id == CustomOutfit)
                return;

            WearOutfit(args.Id);
            RebuildDolls();
        };

        _raised = ToolCheck("helmet", false, on =>
        {
            // It goes where the hat is.
            if (on)
                _stripped.Remove("head");

            RebuildDolls();
        });
        _raised.ToolTip = Loc.GetString("wg-character-studio-raised-tooltip");
        _underwear = Check("wg-studio-tool-underwear", "wg-character-studio-underwear-tooltip", true, ShowUnderwear);

        // Both separations are the same: GridContainer measures with them and then arranges with them swapped.
        var slots = new GridContainer { Columns = 4, HSeparationOverride = 6, VSeparationOverride = 6 };
        foreach (var slot in PreviewSlots)
        {
            _slotBoxes[slot] = Check($"wg-character-studio-slot-{slot.ToLowerInvariant()}", "wg-character-studio-slot-tooltip", true, on =>
            {
                if (on)
                    _stripped.Remove(slot);
                else
                    _stripped.Add(slot);

                RebuildDolls();
            });
            slots.AddChild(_slotBoxes[slot]);
        }

        _garmentFold = MakeFold("garments");
        _garmentFold.Put(Mark("garments", slots));
        _garmentFold.Count(slots, () => _stripped.Count > 0);
        var row = Row(_raised, _underwear);
        row.SeparationOverride = 16;
        return Column(ToolField("outfit", _outfit), row, _garmentFold);
    }

    /// <summary>Has the dolls wear all of an outfit.</summary>
    private void WearOutfit(int outfit)
    {
        _worn = outfit;
        _stripped.Clear();
    }

    /// <summary>Shows the outfit worn, as a custom one once something of it was taken off, and in the boxes what is on.</summary>
    private void FillOutfit()
    {
        foreach (var (slot, box) in _slotBoxes)
        {
            box.Pressed = _outfitSlots.Contains(slot) && !_stripped.Contains(slot);
            Allow(box, Loc.GetString("wg-character-studio-slot-tooltip"), _outfitSlots.Contains(slot) ? null : Loc.GetString("wg-studio-outfit-lacks"));
        }

        var listed = _outfit.GetItemId(_outfit.ItemCount - 1) == CustomOutfit;
        if (_stripped.Count > 0)
        {
            if (!listed)
                _outfit.AddItem(string.Empty, CustomOutfit);

            var name = _worn == PlainOutfit ? Loc.GetString("wg-character-studio-outfit-plain") : _outfits[_worn]?.LocalizedName ?? string.Empty;
            _outfit.SetItemText(_outfit.GetIdx(CustomOutfit), Loc.GetString("wg-studio-outfit-custom", ("outfit", name)));
            _outfit.SelectId(CustomOutfit);
        }
        else
        {
            _outfit.SelectId(_worn);
            if (listed)
                _outfit.RemoveItem(_outfit.GetIdx(CustomOutfit));
        }

        RefreshFolds();
    }

    /// <summary>Shows underwear on the dolls and the canvas or not. The box in Dress and the one under Show are the same.</summary>
    private void ShowUnderwear(bool on)
    {
        _underwear.Pressed = _showUnderwear.Pressed = on;
        RebuildDolls();
    }

    /// <summary>
    /// Puts the picked item back where it goes without this body's own place for it: to where it is as the body stands in a
    /// frame, to where the slot's other items go for one kind, and else to where the game has it.
    /// </summary>
    private void ResetAnchor()
    {
        bool IsPicked(BodyRigAnchor anchor) => (anchor.Slot, anchor.Part) == _pickedAnchor && anchor.Kind == KindFor(_pickedAnchor.Slot);
        if (PoseFrame != null)
            EditFrame((_, frame) => frame.Anchors.RemoveAll(IsPicked));
        else if (CanReset)
            EditBody(body => body.Anchors.RemoveAll(IsPicked));
    }

    /// <summary>
    /// Whether the item picked can go back to a place of the game's own. What a part holds or carries has none, and underwear
    /// and anatomy have a setting for it.
    /// </summary>
    private bool CanReset => PoseFrame != null
                             || KindFor(_pickedAnchor.Slot) != BodyRigItemKind.Any
                             || !BodyRigRules.IsPartAnchor(_pickedAnchor.Slot) && !BodyRigRules.IsUnderwear(_pickedAnchor.Slot) && !BodyRigRules.IsAnatomy(_pickedAnchor.Slot);

    /// <summary>What the item picked is called, with its kind if it is only one.</summary>
    private string AnchorTitle()
    {
        if (!_anchorChoices.Contains(_pickedAnchor))
            return string.Empty;

        var name = AnchorName(_pickedAnchor);
        var kind = KindFor(_pickedAnchor.Slot);
        return kind == BodyRigItemKind.Any
            ? name
            : Loc.GetString("wg-studio-item-title", ("item", name), ("kind", Loc.GetString($"wg-character-studio-item-{kind.ToString().ToLowerInvariant()}")));
    }

    private string AnchorName((BodyRigAnchorSlot Slot, int Part) anchor)
    {
        var name = $"wg-character-studio-anchor-{anchor.Slot.ToString().ToLowerInvariant()}";
        return anchor.Part < 0 ? Loc.GetString(name) : Loc.GetString(name, ("part", PartName(anchor.Part)));
    }

    /// <summary>Shows the settings that go with the tab open, or says why there are none.</summary>
    private void FillDress()
    {
        _anchorPanel.Visible = _mode == StudioMode.Anchors;
        _clothingPanel.Visible = _mode == StudioMode.Clothing;
        var reason = _room == StudioRoom.Dress && _doc.Body != null && _mode == StudioMode.Look ? ModeReason(RoomMode) : null;
        _itemNote.Visible = reason != null;
        if (reason != null)
            _itemNote.SetMessage(reason);

        if (_doc.Body is { } body)
            FillClothing(body);
    }
}