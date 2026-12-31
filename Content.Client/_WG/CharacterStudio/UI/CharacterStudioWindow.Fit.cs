using System.Linq;
using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// How items are fitted beyond being moved, turned and flipped: which of a slot's items an anchor is for, what parts they go
// over or under, the side of their art and the box they go in; the side of garments a part takes its cloth from; and what a
// frame does to all of that on a part.
public sealed partial class CharacterStudioWindow
{
    private static readonly Color BoxColour = Color.FromHex("#7fd4ff");

    private Control _kindRow = default!;
    private OptionButton _anchorKindPick = default!;
    private OptionButton _anchorOrder = default!;
    private Control _anchorOrderRow = default!;
    private OptionButton _anchorBeside = default!;
    private Control _anchorBesideRow = default!;
    private Button _anchorAdvanced = default!;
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
    private StudioClothSides _clothSides = default!;
    private Control _carryPanel = default!;
    private SpinBox _carryTurn = default!;
    private Control _carryPivot = default!;
    private SpinBox _carryX = default!;
    private SpinBox _carryY = default!;
    private StudioClothSides _carrySides = default!;

    /// <summary>Which of the picked slot's items are placed.</summary>
    private BodyRigItemKind _anchorKind;

    /// <summary>The items of a slot that are shown and placed: the kind picked for the slot worked on, all for the others.</summary>
    private BodyRigItemKind KindFor(BodyRigAnchorSlot slot)
    {
        return slot == _pickedAnchor.Slot && Array.IndexOf(BodyRigFit.KindsOf(slot), _anchorKind) >= 0 ? _anchorKind : BodyRigItemKind.Any;
    }

    private Control BuildKindRow()
    {
        _anchorKindPick = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-kind-tooltip") };
        _anchorKindPick.OnItemSelected += args => PickKind((BodyRigItemKind) args.Id);
        return _kindRow = Field("wg-character-studio-anchor-kind", _anchorKindPick);
    }

    private Control BuildFitPanel()
    {
        _anchorOrder = Options<BodyRigOrder>("wg-character-studio-anchor-order", SetOrder);
        _anchorOrder.ToolTip = Loc.GetString("wg-character-studio-anchor-order-tooltip");
        _anchorOrderRow = Field("wg-character-studio-anchor-order", _anchorOrder);
        _anchorBeside = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-anchor-beside-tooltip") };
        _anchorBeside.OnItemSelected += args => EditAnchor(anchor => anchor.Beside[Facing] = args.Id);
        _anchorBesideRow = Field("wg-character-studio-anchor-beside", _anchorBeside);
        _anchorViewRow = Field("wg-character-studio-anchor-view", _anchorView);
        _anchorAdvanced = new Button
        {
            Text = Loc.GetString("wg-character-studio-advanced"),
            ToolTip = Loc.GetString("wg-character-studio-anchor-advanced-tooltip"),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        _anchorAdvanced.OnToggled += _ => FillAnchors();
        _anchorLevel = Options<BodyRigLevel>("wg-character-studio-anchor-level", level => EditAnchor(anchor => anchor.Levels[Facing] = level));
        _anchorLevel.ToolTip = Loc.GetString("wg-character-studio-anchor-level-tooltip");
        _anchorLevelRow = Field("wg-character-studio-anchor-level", _anchorLevel);
        _anchorBoxed = Check("wg-character-studio-anchor-box", "wg-character-studio-anchor-box-tooltip", false, SetBoxed);
        _boxLeft = Number(0, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Left = value }));
        _boxTop = Number(0, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Top = value }));
        _boxWidth = Number(1, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Width = value }));
        _boxHeight = Number(1, BodyRigRules.MaxCanvas, value => EditBox(box => box with { Height = value }));
        _boxHold = Options<BodyRigHold>("wg-character-studio-box-hold", hold => EditBox(box => box with { Hold = hold }));
        _boxHold.ToolTip = Loc.GetString("wg-character-studio-box-hold-tooltip");
        _boxStretch = Options<BodyRigStretch>("wg-character-studio-box-stretch", stretch => EditBox(box => box with { Stretch = stretch }));
        _boxStretch.ToolTip = Loc.GetString("wg-character-studio-box-stretch-tooltip");
        _boxPlace = Column(
            Field("wg-character-studio-box-left", _boxLeft),
            Field("wg-character-studio-box-top", _boxTop),
            Field("wg-character-studio-box-width", _boxWidth),
            Field("wg-character-studio-box-height", _boxHeight),
            Field("wg-character-studio-box-hold", _boxHold));
        _rootFound = Check("wg-character-studio-root-find", "wg-character-studio-root-find-tooltip", true, SetRootFound);
        _rootX = Number(0, BodyRigRules.MaxCanvas - 1, value => EditBox(box => box with { RootX = value }));
        _rootY = Number(0, BodyRigRules.MaxCanvas - 1, value => EditBox(box => box with { RootY = value }));
        _rootAt = Column(
            Field("wg-character-studio-root-x", _rootX),
            Field("wg-character-studio-root-y", _rootY));
        _rootRows = Column(_rootFound, _rootAt);
        _boxRows = Column(Field("wg-character-studio-box-stretch", _boxStretch), _boxPlace, _rootRows);
        return Column(_anchorOrderRow, _anchorBesideRow, _anchorAdvanced, _anchorViewRow, _anchorLevelRow, _anchorBoxed, _boxRows);
    }

    /// <summary>Picks which of the slot's items are placed. A kind has a place of its own from its first change on.</summary>
    public void PickKind(BodyRigItemKind kind)
    {
        _anchorKind = kind;
        FillAnchors();
    }

    /// <summary>Fills in how the picked item is fitted.</summary>
    private void FillFit(BodyRigData body, BodyRigAnchor? standing, BodyRigAnchor? anchor)
    {
        var slot = _pickedAnchor.Slot;
        var kinds = BodyRigFit.KindsOf(slot);
        _kindRow.Visible = kinds.Length > 0;
        _anchorKindPick.Clear();
        foreach (var kind in kinds.Prepend(BodyRigItemKind.Any))
        {
            _anchorKindPick.AddItem(Loc.GetString($"wg-character-studio-item-{kind.ToString().ToLowerInvariant()}"), (byte) kind);
        }

        _anchorKindPick.SelectId((byte) KindFor(slot));

        var item = BodyRigFit.IsItem(slot);
        _anchorOrderRow.Visible = item;
        _anchorAdvanced.Visible = item;
        var advanced = item && _anchorAdvanced.Pressed;
        _anchorViewRow.Visible = advanced || BodyRigRules.IsAnatomy(slot);
        _anchorView.SelectId(anchor?.View[Facing] ?? 0);
        _anchorBoxed.Visible = advanced;
        _anchorLevelRow.Visible = advanced;
        _anchorLevel.SelectId((byte) (anchor?.Levels[Facing] ?? BodyRigLevel.None));
        _anchorLevel.SetItemDisabled(_anchorLevel.GetIdx((byte) BodyRigLevel.AsDrawn), PoseFrame == null);

        var order = anchor?.Orders[Facing] ?? BodyRigOrder.None;
        _anchorOrder.SelectId((byte) order);
        // The standing body has nothing to go back from.
        _anchorOrder.SetItemDisabled(_anchorOrder.GetIdx((byte) BodyRigOrder.Top), PoseFrame == null);
        _anchorBesideRow.Visible = item && order is BodyRigOrder.Over or BodyRigOrder.Under;
        _anchorBeside.Clear();
        for (var i = 0; i < body.Parts.Count; i++)
        {
            _anchorBeside.AddItem(PartName(i), i);
        }

        if (_anchorBesideRow.Visible && anchor!.Beside[Facing] >= 0 && anchor.Beside[Facing] < body.Parts.Count)
            _anchorBeside.SelectId(anchor.Beside[Facing]);

        var box = BoxShown(standing, anchor);
        _anchorBoxed.Pressed = box.IsSet;
        _boxRows.Visible = advanced && box.IsSet;
        if (!_boxRows.Visible)
            return;

        _boxLeft.OverrideValue(box.Left);
        _boxTop.OverrideValue(box.Top);
        _boxWidth.OverrideValue(box.Width);
        _boxHeight.OverrideValue(box.Height);
        _boxHold.SelectId((byte) box.Hold);
        _boxStretch.SelectId((byte) box.Stretch);
        // Only what is held has a grip.
        foreach (var hold in new[] { BodyRigHold.Grip, BodyRigHold.Mouth })
        {
            _boxHold.SetItemDisabled(_boxHold.GetIdx((byte) hold), slot != BodyRigAnchorSlot.Hand);
        }

        // Only what hangs down a back is split at a tail, and what is only split stays where it is.
        foreach (var stretch in new[] { BodyRigStretch.Drape, BodyRigStretch.Split })
        {
            _boxStretch.SetItemDisabled(_boxStretch.GetIdx((byte) stretch), slot != BodyRigAnchorSlot.Neck);
        }

        _boxPlace.Visible = box.Stretch != BodyRigStretch.Split;
        _rootRows.Visible = box.Splits;
        _rootFound.Pressed = !box.HasRoot;
        _rootAt.Visible = box.HasRoot;
        _rootX.OverrideValue(box.RootX);
        _rootY.OverrideValue(box.RootY);
    }

    /// <summary>Has the tail's root be found, or be where it is found now until it is moved.</summary>
    private void SetRootFound(bool found)
    {
        if (ShownBody is not { } shown)
            return;

        var root = BodyRigDrape.Root(shown, BodyRigRules.Showing(shown, BodyRigRules.AllPresent(shown)), Facing);
        var middle = BodyRigFit.Middle(shown);
        EditBox(box => box with
        {
            RootX = found ? -1 : (int) Math.Round(root?.X ?? middle.X),
            RootY = found ? -1 : (int) Math.Round(root?.Y ?? middle.Y),
        });
    }

    private void SetOrder(BodyRigOrder order)
    {
        EditAnchor(_pickedAnchor, (body, anchor) =>
        {
            anchor.Orders[Facing] = order;
            if (order is not (BodyRigOrder.Over or BodyRigOrder.Under))
                anchor.Beside[Facing] = -1;
            else if (anchor.Beside[Facing] < 0)
                anchor.Beside[Facing] = PickedPart != null ? _pick.Id : Math.Max(0, body.Parts.FindIndex(part => part.Kind == BodyRigKind.Tail));
        });
    }

    /// <summary>The box an item is in here: a frame's own, or the standing body's while the frame says nothing of it.</summary>
    private BodyRigBox BoxShown(BodyRigAnchor? standing, BodyRigAnchor? anchor)
    {
        var own = anchor?.Boxes[Facing] ?? default;
        return own.IsSet || own.IsNoBox ? own : standing?.Boxes[Facing] ?? default;
    }

    /// <summary>
    /// Puts the picked item in a box as large as what shows of it, where it is, or takes it out and leaves it there. In a
    /// frame, that undoes a box of the standing body too.
    /// </summary>
    private void SetBoxed(bool on)
    {
        if (_doc.Body is not { } shown || !BodyRigFit.IsItem(_pickedAnchor.Slot))
            return;

        var (slot, part) = _pickedAnchor;
        var (place, _) = SettledPlace(shown, slot, part);
        var art = SampleArt(shown, slot, part, place.Side(Facing));
        EditAnchor(_pickedAnchor, (body, anchor) =>
        {
            // What the standing body moves it by is added to what a frame does.
            var standing = PoseFrame == null ? null : StandingAnchor(body, slot, part);
            var other = new Vector2i(standing?.X[Facing] ?? 0, standing?.Y[Facing] ?? 0);
            if (on)
            {
                var plain = place;
                var low = new Vector2(float.MaxValue);
                var high = new Vector2(float.MinValue);
                foreach (var point in art.Points)
                {
                    low = Vector2.Min(low, plain.Put(point));
                    high = Vector2.Max(high, plain.Put(point));
                }

                if (art.Points.Count == 0)
                    (low, high) = (-Vector2.One, Vector2.One);

                var at = BodyRigFit.Middle(body) + (Vector2) place.Move - (Vector2) other;
                var left = (int) MathF.Floor(at.X + low.X);
                var top = (int) MathF.Floor(at.Y + low.Y);
                var box = new BodyRigBox(left, top, (int) MathF.Ceiling(at.X + high.X) - left, (int) MathF.Ceiling(at.Y + high.Y) - top);
                anchor.Boxes[Facing] = box.Moved(0, 0, body.Canvas) is { IsSet: true } fits ? fits : new BodyRigBox(0, 0, body.Canvas, body.Canvas);
                anchor.X[Facing] = anchor.Y[Facing] = 0;
                return;
            }

            anchor.Boxes[Facing] = standing?.Boxes[Facing].IsSet == true ? BodyRigBox.NoBox : default;
            (anchor.X[Facing], anchor.Y[Facing]) = place.Move - other;
        });
    }

    private void EditBox(Func<BodyRigBox, BodyRigBox> edit)
    {
        EditAnchor(_pickedAnchor, (body, anchor) =>
        {
            var box = edit(BoxShown(StandingAnchor(body, _pickedAnchor.Slot, _pickedAnchor.Part), anchor));
            var left = Math.Clamp(box.Left, 0, body.Canvas - 1);
            var top = Math.Clamp(box.Top, 0, body.Canvas - 1);
            anchor.Boxes[Facing] = box with
            {
                Left = left,
                Top = top,
                Width = Math.Clamp(box.Width, 1, body.Canvas - left),
                Height = Math.Clamp(box.Height, 1, body.Canvas - top),
                RootX = Math.Min(box.RootX, body.Canvas - 1),
                RootY = Math.Min(box.RootY, body.Canvas - 1),
            };
        });
    }

    /// <summary>What shows of the item an anchor is shown by, from a side.</summary>
    private BodyRigItemArt SampleArt(BodyRigData body, BodyRigAnchorSlot slot, int part, int side)
    {
        return _samples.Art(slot, part >= 0 ? body.Parts[part] : null, side, KindFor(slot), _bodies.GetHuman());
    }

    /// <summary>How an item sits in the facing and the frame shown, before its part moves it, and which part that is.</summary>
    private (BodyRigPlace Place, int Carrier) SettledPlace(BodyRigData body, BodyRigAnchorSlot slot, int part)
    {
        var item = BodyRigFit.IsItem(slot);
        BodyRigItemArt Art(int side) => SampleArt(body, slot, part, side);
        var (anchor, carrier, place) = BodyRigSeat.Of(
            new BodyRigStance(body, BodyRigRules.Showing(body, BodyRigRules.AllPresent(body)), Facing, PoseFrame),
            StandingAnchor(body, slot, part) ?? new BodyRigAnchor { Slot = slot, Part = part },
            KindFor(slot),
            BodyRigItemKind.LongWeapon,
            item ? Art : null);
        if (item && (place.Box.IsSet || place.Level == BodyRigLevel.Level))
            place = BodyRigFit.Settle(body, anchor.Slot, place, Art(place.Side(Facing)));

        return (place, carrier);
    }

    /// <summary>The box of the picked item, over the items.</summary>
    private void DrawBox(DrawingHandleScreen handle, BodyRigData body, float cell)
    {
        if (PickedAnchor is not { } picked || SettledPlace(body, picked.Slot, picked.Part).Place.Box is not { IsSet: true } box)
            return;

        if (box is { Splits: true, HasRoot: true })
            handle.DrawCircle(FromBody(new Vector2(box.RootX + 0.5f, box.RootY + 0.5f)) * cell, MathF.Max(3, cell / 2), BoxColour, false);

        if (box.Stretch == BodyRigStretch.Split)
            return;

        var from = FromBody(new Vector2(box.Left, box.Top)) * cell;
        handle.DrawRect(UIBox2.FromDimensions(from, new Vector2(box.Width, box.Height) * cell), BoxColour, false);
    }

    private Control BuildClothSide()
    {
        _clothSides = new StudioClothSides(false, Field);
        _clothSides.Edited += edit => EditPart(part => edit(part.Cloth));
        // The garments are picked below.
        _clothSides.Garment.Parent!.Visible = false;
        return _clothSides;
    }

    private void FillClothSide(BodyRigPart? part)
    {
        // Only cloth of a human part has sides.
        _clothSides.Visible = part != null && Array.Exists(part.Wears, BodyRigRules.IsHuman);
        _clothSides.Slot = _perGarment ? _garment : -1;
        _clothSides.Fill(part?.Cloth, Facing);
    }

    /// <summary>What a frame does to all that is on the picked part, and to the cloth it wears.</summary>
    private Control BuildCarryPanel()
    {
        _carryTurn = Number(-360, 360, value => EditFrame((body, frame) => StudioBody.TurnCarried(body, frame, _pick.Id, Facing, value)));
        _carryTurn.ToolTip = Loc.GetString("wg-character-studio-carry-turn-tooltip");
        _carryX = Number(0, BodyRigRules.MaxCanvas, value => EditCarry(part => part.PivotX[Facing] = Math.Min(value, _doc.Body!.Canvas)));
        _carryY = Number(0, BodyRigRules.MaxCanvas, value => EditCarry(part => part.PivotY[Facing] = Math.Min(value, _doc.Body!.Canvas)));
        _carryPivot = Column(
            Field("wg-character-studio-carry-x", _carryX),
            Field("wg-character-studio-carry-y", _carryY));
        _carryPivot.ToolTip = Loc.GetString("wg-character-studio-carry-pivot-tooltip");
        _carrySides = new StudioClothSides(true, Field);
        _carrySides.Edited += edit => EditCarry(part => edit(part.Cloth ??= new BodyRigClothSides()));
        _carrySides.Picked += FillCarry;
        return _carryPanel = Column(Heading("wg-character-studio-carry"), Field("wg-character-studio-carry-turn", _carryTurn), _carryPivot, _carrySides);
    }

    private void EditCarry(Action<BodyRigFramePart> edit)
    {
        if (PickedPart == null)
            return;

        EditFrame((_, frame) =>
        {
            edit(frame.Ensure(_pick.Id));
            frame.Parts.RemoveAll(part => part.IsEmpty);
        });
    }

    private void FillCarry()
    {
        _carryPanel.Visible = PoseFrame != null && PickedPart != null && _mode == StudioMode.Arrange;
        if (!_carryPanel.Visible)
            return;

        var changed = PoseFrame!.Get(_pick.Id);
        var turn = changed?.Turn[Facing] ?? 0;
        _carryTurn.OverrideValue(turn > 180 ? turn - 360 : turn);
        _carryPivot.Visible = turn != 0;
        _carryX.OverrideValue(changed?.PivotX[Facing] ?? 0);
        _carryY.OverrideValue(changed?.PivotY[Facing] ?? 0);
        // Clothing isn't fitted to what loops.
        _carrySides.Visible = PickedLoop == null && Array.Exists(PickedPart!.Wears, BodyRigRules.IsHuman);
        _carrySides.Fill(changed?.Cloth, Facing);
    }
}
