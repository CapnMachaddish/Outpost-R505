using System.Numerics;
using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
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

// What the panels show of the layer and the item picked, and the edits that their controls make.
public sealed partial class CharacterStudioWindow
{
    /// <summary>Where exported art goes, under the game's own user data folder.</summary>
    private static readonly ResPath ExportFolder = new("/CharacterStudio");

    private readonly List<(BodyRigAnchorSlot Slot, int Part)> _anchorChoices = new();
    private (BodyRigAnchorSlot Slot, int Part) _pickedAnchor = (BodyRigAnchorSlot.Hair, -1);
    private bool _busy;

    /// <summary>Where anatomy goes by itself on the body as it is.</summary>
    private readonly Dictionary<BodyRigAnchorSlot, BodyRigAnchor> _ownPlaces = new();

    /// <summary>The item turned last, how its anchor was left, and where it belongs but for rounding.</summary>
    private ((BodyRigAnchorSlot, int) Anchor, int Facing, Vector2i Left, Vector2 Exact)? _turned;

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

    /// <summary>Fills in every panel from what is picked.</summary>
    private void FillInspector()
    {
        FillAnchors();
        FillPaint();
        FillBuild();
        FillDress();
        if (PickedMarking is { } marking)
            FillMarking(marking);
    }

    private void FillBody(BodyRigData body)
    {
        _bodyName.Text = _doc.BodyName;
        _canvasSize.SelectId(body.Canvas);
        var large = _canvasSize.GetIdx(BodyRigRules.MaxCanvas);
        _canvasSize.SetItemDisabled(large, _bodies.Limits.MaxCanvas < BodyRigRules.MaxCanvas);
        _frameX.OverrideValue(body.FrameX);
        _frameY.OverrideValue(body.FrameY);
    }

    private void FillPart(BodyRigData body, BodyRigPart part)
    {
        _partName.Text = part.Name;
        _kind.SelectId((int) part.Kind);
        _side.SelectId((int) part.Side);
        FillAttached(body, part);
        _tint.SelectId((int) part.Tint);
        _tintColourRow.Visible = part.Tint == BodyRigTint.Custom;
        _tintColour.Color = BodyRigRules.FromColour(part.Colour);
        FillAbility(body, part, _holds, BodyRigAbility.Holds, _bodies.Limits.MaxHolders);
        FillAbility(body, part, _moves, BodyRigAbility.Moves, _bodies.Limits.MaxMovers);
        _wing.Pressed = BodyRigRules.Can(part, BodyRigAbility.Wing);
        _placeHeld.Visible = BodyRigRules.TakesAnchor(part, BodyRigAnchorSlot.Hand);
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
            _anchorSlot.AddName(AnchorName((slot, part)), _anchorChoices.Count);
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
        _anchorReset.Visible = CanReset;
        _anchorReset.Disabled = anchor?.Kind != kind;
        _anchorReset.ToolTip = PoseFrame != null ? Loc.GetString("wg-character-studio-anchor-reset-tooltip")
            : kind != BodyRigItemKind.Any ? Loc.GetString("wg-character-studio-anchor-reset-kind-tooltip")
            : null;
        _anchorNote.SetMessage(Loc.GetString(PoseFrame != null ? "wg-character-studio-anchor-note-frame" : "wg-character-studio-anchor-note"));
        _fitGarment.Visible = BodyRigRules.IsUnderwear(_pickedAnchor.Slot) && PoseFrame == null;
        if (_fitGarment.Visible)
        {
            _fitGarment.Pressed = standing != null;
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
            _anchorPart.AddName(PartName(i), i);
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
        FinishPanel();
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
        for (var f = 0; f < _placementAt.Length && _placementCells.Visible; f++)
        {
            _placementAt[f].SelectId((int) marking.PlacementAt(f));
        }

        _placementSummary.Visible = marking.Sides != 0;
        _placement.ToolTip = hint;

        // New art may take a 64 custom body's whole canvas; a saved marking's art keeps the size it was saved with.
        var large = marking.Art?.Size == CustomMarkingRules.LargeFrameSize;
        _largeCanvas.Pressed = large;
        _largeCanvas.Visible = marking.Art != null && (large || _doc.Body?.Canvas == CustomMarkingRules.LargeFrameSize);
        Allow(_largeCanvas, Loc.GetString("wg-custom-marking-editor-canvas-large-tooltip"),
            marking.Entry != null || marking.Worn != null ? Loc.GetString("wg-character-studio-reason-canvas")
            : _doc.Body?.Canvas != CustomMarkingRules.LargeFrameSize ? Loc.GetString("wg-character-studio-reason-frame")
            : null);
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
