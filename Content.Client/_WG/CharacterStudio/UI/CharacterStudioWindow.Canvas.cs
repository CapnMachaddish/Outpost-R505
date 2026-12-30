using System.Numerics;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.CharacterStudio.UI;

// What the canvas shows besides the art drawn on, and its modes that move things: the art, the anchors, the frame.
public sealed partial class CharacterStudioWindow
{
    /// <summary>How near the cursor an anchor's pin has to be to be grabbed, in pixels.</summary>
    private const float GrabRange = 5;

    /// <summary>How strongly the items at the anchors are drawn over the body.</summary>
    private const float ItemAlpha = 0.85f;

    private static readonly Color BoneColour = Color.FromHex("#4FD3FF").WithAlpha(0.45f);
    private static readonly Color BoneHover = Color.FromHex("#FFC53D");
    private static readonly Color JointColour = Color.White.WithAlpha(0.8f);
    private static readonly Color PinColour = Color.FromHex("#4FD3FF");
    private static readonly Color PinPicked = Color.FromHex("#FFC53D");
    private static readonly Color FrameColour = Color.FromHex("#FFC53D").WithAlpha(0.9f);

    private readonly StudioStack _stack = new();
    private readonly StudioSamples _samples = new();

    /// <summary>Parts not drawn on the canvas, and markings by key.</summary>
    private readonly HashSet<int> _hidden = new();

    private readonly HashSet<int> _hiddenMarkings = new();

    /// <summary>Each part's middle in the facing shown, for its bones; null where it draws nothing.</summary>
    private readonly List<Vector2?> _centres = new();

    private StudioMode _mode = StudioMode.Draw;

    /// <summary>The row under the cursor in the layer list.</summary>
    private StudioPick? _hovered;

    /// <summary>The art as the dolls last took it, to draw what changed since over a dressed one.</summary>
    private CustomMarkingArt _bakedArt = new();

    /// <summary>Where a drag started, and what it moves.</summary>
    private Vector2i? _dragFrom;

    private CustomMarkingArt? _dragArt;

    /// <summary>How far the art was moved in the facing shown, for what moves along when it goes into the document.</summary>
    private Vector2i? _movedBy;

    private (BodyRigAnchorSlot Slot, int Part)? _dragAnchor;

    /// <summary>How far an anchor or the frame has been dragged.</summary>
    private Vector2i _dragged;

    public void SetMode(StudioMode mode)
    {
        if (ModeReason(mode) != null)
            return;

        MakeRoomForInspector();
        // Items are on the body, and in the frame picked; a marking's art is over the standing body.
        if (mode == StudioMode.Anchors && PickedMarking != null)
            Pick(StudioPick.Body);

        // Both are for the standing body, though the frame picked isn't shown while a marking is.
        if (mode is StudioMode.Clothing or StudioMode.Frame or StudioMode.Organs)
            LeaveFrame();

        EndStroke();
        var rebuild = mode != _mode && (mode == StudioMode.Clothing || _mode == StudioMode.Clothing);
        _mode = mode;
        // The dolls show the garment worked on only in that mode, where they have an outfit on to show it with.
        if (rebuild)
        {
            if (mode == StudioMode.Clothing && _outfit.SelectedId == 0)
                _outfit.SelectId(PlainOutfit);

            RebuildDolls();
        }

        UpdateMode();
        UpdateStack();
        UpdateMirror();
        UpdateTools();
        _filling = true;
        FillInspector();
        FillPoses();
        _filling = false;
        FillOrgans();
        FollowGarment();
    }

    /// <summary>Why a mode has nothing to work on, or null when it does.</summary>
    private string? ModeReason(StudioMode mode)
    {
        return mode switch
        {
            StudioMode.Arrange when !CanDraw => NothingPicked,
            StudioMode.Clothing or StudioMode.Anchors or StudioMode.Frame when _doc.Body == null => Loc.GetString("wg-character-studio-reason-custom"),
            StudioMode.Anchors when AnchorChoices(_doc.Body!).Count == 0 => Loc.GetString("wg-character-studio-reason-loop-items"),
            StudioMode.Clothing or StudioMode.Frame when PoseFrame != null => Loc.GetString("wg-character-studio-reason-standing"),
            StudioMode.Frame when _doc.Body!.Canvas == BodyRigRules.FrameSize => Loc.GetString("wg-character-studio-reason-frame"),
            StudioMode.Frame when Art.Size != _doc.Body!.Canvas => Loc.GetString("wg-character-studio-reason-frame-canvas"),
            _ => null,
        };
    }

    /// <summary>Goes back to drawing when the mode has nothing to work on any more.</summary>
    private void CheckMode()
    {
        if (ModeReason(_mode) != null || _mode == StudioMode.Anchors && PickedMarking != null)
            _mode = StudioMode.Draw;
    }

    private void UpdateMode()
    {
        CheckMode();
        _fadeItems.Visible = _mode == StudioMode.Anchors;
        foreach (var (mode, button) in _modeButtons)
        {
            button.Pressed = mode == _mode;
            Allow(button, Loc.GetString($"wg-character-studio-mode-{mode.ToString().ToLowerInvariant()}-tooltip"), ModeReason(mode));
        }
    }

    /// <summary>Remakes what the canvas draws a custom body from, in the facing shown.</summary>
    private void UpdateStack()
    {
        _centres.Clear();
        var body = ShownBody;
        if (body != null)
        {
            for (var i = 0; i < body.Parts.Count; i++)
            {
                _centres.Add(StudioBody.Centre(body, i, Facing));
            }
        }

        UpdateClothingPixels();
        UpdateGhost();
        _showBones.Visible = body != null;
        _isolate.Visible = PickedPart != null;
        _canvas.ArtTint = PickedPart is { } tinted ? BodyRigRules.TintOf(tinted, Skin, Eyes) : Color.White;
        _stack.Isolated = _isolate.Pressed && PickedPart != null;
        if (_dressed.Pressed)
        {
            _canvas.DrawStack = DrawDressed;
        }
        else if (body != null && PickedMarking == null)
        {
            _stack.Update(body, Facing, PickedPart != null ? _pick.Id : -1, _hidden, Skin, Eyes);
            _canvas.DrawStack = DrawBodyStack;
        }
        else
        {
            _canvas.DrawStack = null;
        }
    }

    /// <summary>
    /// A custom body with the edited part in its place among the others: the body doll's layers, with what it draws
    /// of the body replaced by the parts as they are now.
    /// </summary>
    private void DrawBodyStack(DrawingHandleScreen handle, float cell, Action art)
    {
        var box = _canvas.PixelSizeBox;
        if (!_showBody.Pressed)
        {
            art();
            return;
        }

        // Alone, the part is drawn among the body's other parts only, without hair and markings over it. So is a body
        // that can't be worn as it is, as the doll then has its species' own.
        if (_stack.Isolated || _body is not { } doll || _markings.RigOf(doll) == null || !_entMan.TryGetComponent(doll, out SpriteComponent? sprite))
        {
            for (var depth = 0; depth < StudioStack.Depths; depth++)
            {
                _stack.DrawDepth(handle, depth, box, art);
            }

            return;
        }

        var sprites = _entMan.System<SpriteSystem>();
        var origin = _markings.CanvasOffset(doll, Art.Size);
        var leftOut = new HashSet<int>();
        if (!_showHair.Pressed)
            _markings.GetHairLayers((doll, sprite), leftOut);

        var shaders = _canvas.ShadersFor(doll, sprite);
        var from = 0;
        for (var depth = 0; depth < StudioStack.Depths; depth++)
        {
            if (sprites.LayerMapTryGet((doll, sprite), StudioStack.LayerKey(depth), out var at, false))
            {
                CustomMarkingCanvas.DrawBody(handle, sprite, Facing, from, at, _canvas.PixelSize, shaders, null, null, leftOut, Art.Size, origin);
                // The runs over it are drawn with the stack too.
                from = _bodies.TryGetTop((doll, sprite), StudioStack.LayerKey(depth), out var top) ? top + 1 : at + 1;
            }

            _stack.DrawDepth(handle, depth, box, art);
        }

        CustomMarkingCanvas.DrawBody(handle, sprite, Facing, from, int.MaxValue, _canvas.PixelSize, shaders, null, null, leftOut, Art.Size, origin);
    }

    /// <summary>The preview doll in its outfit, as the game draws it, with what was drawn since it was last made on top.</summary>
    private void DrawDressed(DrawingHandleScreen handle, float cell, Action art)
    {
        if (_dolls[Facing] is { } doll && _entMan.EntityExists(doll))
        {
            var middle = (FrameCorner + new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2) * cell;
            var sprites = _entMan.System<SpriteSystem>();
            sprites.ForceUpdate(doll);

            // Art at the hair anchor is drawn on upright, so the doll lies as it does from there.
            var hair = _markings.HairPlace(doll, Placement, Art.Size, Facing);
            middle += hair.Find(-(Vector2) hair.Move) * cell;
            var sprite = _entMan.GetComponent<SpriteComponent>(doll);
            var rotation = sprite.Rotation;
            sprites.SetRotation((doll, sprite), rotation + Angle.FromDegrees(hair.Turn));
            handle.DrawEntity(doll, middle, new Vector2(hair.Flip ? -cell : cell, cell), Angle.Zero, Angle.Zero, Directions[Facing]);
            sprites.SetRotation((doll, sprite), rotation);
        }

        if (!CanDraw || Art.Size != _bakedArt.Size)
            return;

        var frame = Math.Min(_frame, _bakedArt.Frames - 1);
        for (var y = 0; y < Art.Size; y++)
        {
            for (var x = 0; x < Art.Size; x++)
            {
                var pixel = Art.GetPixel(_frame, Facing, x, y);
                if (pixel.A != 0 && pixel != _bakedArt.GetPixel(frame, Facing, x, y))
                    handle.DrawRect(CustomMarkingCanvas.Cells(x, y, 1, cell), CustomMarkingArt.ToColor(pixel) * _canvas.ArtTint);
            }
        }
    }

    /// <summary>Where the human frame's corner is on the canvas: its own corner, but for art on a 64 body's whole canvas.</summary>
    private Vector2 FrameCorner => _doc.Body is { } body && Art.Size == body.Canvas
        ? new Vector2(body.FrameX, body.FrameY)
        : Vector2.Zero;

    /// <summary>A point of the body's canvas, in canvas pixels.</summary>
    private Vector2 FromBody(Vector2 point)
    {
        return _doc.Body is { } body && Art.Size != body.Canvas ? point - new Vector2(body.FrameX, body.FrameY) : point;
    }

    private void DrawOverlay(DrawingHandleScreen handle, float cell)
    {
        if (_mode == StudioMode.Organs)
            DrawOrgans(handle, cell);

        if (_doc.Body is not { } body)
            return;

        DrawGhost(handle);
        if (_showBones.Pressed && _mode is StudioMode.Draw or StudioMode.Arrange)
            DrawBones(handle, body, cell);

        switch (_mode)
        {
            case StudioMode.Clothing:
                DrawClothing(handle, body, cell);
                break;
            case StudioMode.Anchors:
                DrawAnchors(handle, body, cell);
                break;
            case StudioMode.Frame:
                var room = body.Canvas - BodyRigRules.FrameSize;
                var corner = new Vector2i(Math.Clamp(body.FrameX + _dragged.X, 0, room), Math.Clamp(body.FrameY + _dragged.Y, 0, room));
                handle.DrawRect(CustomMarkingCanvas.Cells(corner.X, corner.Y, BodyRigRules.FrameSize, cell), FrameColour, false);
                break;
        }
    }

    /// <summary>A line from each part's middle to what it is attached to. The hovered part's own lines stand out.</summary>
    private void DrawBones(DrawingHandleScreen handle, BodyRigData body, float cell)
    {
        var hovered = _hovered is { Kind: StudioPickKind.Part } row ? row.Id : -1;
        if (_hovered == null && PickedPart != null)
            hovered = _pick.Id;

        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < body.Parts.Count && i < _centres.Count; i++)
            {
                var parent = body.Parts[i].Parent;
                var near = i == hovered || parent == hovered && hovered >= 0;
                if (near != (pass == 1) || parent < 0 || _centres[i] is not { } from || _centres[parent] is not { } to)
                    continue;

                handle.DrawLine(FromBody(from) * cell, FromBody(to) * cell, near ? BoneHover : BoneColour);
            }
        }

        for (var i = 0; i < _centres.Count; i++)
        {
            if (_centres[i] is { } centre)
                handle.DrawCircle(FromBody(centre) * cell, MathF.Max(2, cell / 5), i == hovered ? BoneHover : JointColour);
        }
    }

    /// <summary>Where an item's middle sits on the body's canvas, with its offset while it is being dragged.</summary>
    private Vector2 PinOf(BodyRigData body, BodyRigAnchorSlot slot, int part)
    {
        var place = PlaceOf(body, slot, part);
        var pin = FromMiddle(body, slot, part, place) + HumanMiddle(body) + (Vector2) place.Move;
        return _dragAnchor == (slot, part) ? pin + _dragged : pin;
    }

    /// <summary>The middle of the human frame, which items turn about.</summary>
    private static Vector2 HumanMiddle(BodyRigData body)
    {
        return new Vector2(body.FrameX, body.FrameY) + new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2;
    }

    /// <summary>Where the middle of an item's art is from the middle of its sprite, turned so far.</summary>
    private Vector2 FromMiddle(BodyRigData body, BodyRigAnchorSlot slot, int part, BodyRigPlace place)
    {
        var middle = SampleOf(body, slot, part, place).Middle;
        return place.Put(middle - new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2);
    }

    /// <summary>The sprites an item is shown by as it sits there, the first at the bottom, and the middle of their art.</summary>
    private (List<(Texture Texture, Color Color)> Textures, Vector2 Middle) SampleOf(BodyRigData body, BodyRigAnchorSlot slot, int part, BodyRigPlace place)
    {
        var facing = place.View > 0 ? place.View - 1 : Facing;
        return BodyRigRules.IsAnatomy(slot)
            ? _samples.Get(slot, _dolls[Facing], facing)
            : _samples.Get(slot, part >= 0 ? body.Parts[part] : null, facing);
    }

    /// <summary>The anchor of a slot as the body stands; for anatomy without one, where it goes by itself.</summary>
    private BodyRigAnchor? StandingAnchor(BodyRigData body, BodyRigAnchorSlot slot, int part)
    {
        if (body.GetAnchor(slot, part) is var known && (known != null || !BodyRigRules.IsAnatomy(slot)))
            return known;

        // Found from the art, which is too much for each time the screen is drawn.
        if (!_ownPlaces.TryGetValue(slot, out var place))
            _ownPlaces[slot] = place = BodyRigAnatomy.Default(body, slot);

        return place;
    }

    /// <summary>How an item sits in the facing and the frame shown, moved along with the part it is on.</summary>
    private BodyRigPlace PlaceOf(BodyRigData body, BodyRigAnchorSlot slot, int part)
    {
        var frame = PoseFrame;
        var anchors = new List<BodyRigAnchor?> { StandingAnchor(body, slot, part), frame?.GetAnchor(slot, part) };
        var place = BodyRigPlace.Of(body, slot, Facing, anchors);
        if (frame == null)
            return place;

        var carrier = BodyRigPose.Carrier(body, slot, part);
        if (carrier >= 0)
            place.Move += PosedMoves(body, frame)[carrier][Facing];

        return place;
    }

    /// <summary>The items to draw at the anchors and how strongly, the picked one last so that it is on top.</summary>
    private List<((BodyRigAnchorSlot Slot, int Part) Anchor, float Alpha)> ShownItems()
    {
        var shown = new List<((BodyRigAnchorSlot Slot, int Part) Anchor, float Alpha)>();
        var others = _fadeItems.Pressed && PickedAnchor != null ? StudioStack.IsolatedAlpha : ItemAlpha;
        foreach (var anchor in _anchorChoices)
        {
            if (anchor != PickedAnchor && !BodyRigRules.IsUnderwear(anchor.Slot))
                shown.Add((anchor, others));
        }

        if (PickedAnchor is { } picked)
            shown.Add((picked, ItemAlpha));

        return shown;
    }

    /// <summary>Every slot's everyday item where its anchor puts it, with a pin in its middle to drag.</summary>
    private void DrawAnchors(DrawingHandleScreen handle, BodyRigData body, float cell)
    {
        foreach (var ((slot, part), alpha) in ShownItems())
        {
            var place = PlaceOf(body, slot, part);
            if (place.Hidden)
                continue;

            var (textures, middle) = SampleOf(body, slot, part, place);
            foreach (var (texture, color) in textures)
            {
                // The sprite's own middle, which it is turned about, from that of its art.
                var off = place.Put((Vector2) texture.Size / 2 - middle);
                var size = (Vector2) texture.Size * place.Factor;
                var box = UIBox2.FromDimensions(FromBody(PinOf(body, slot, part) + off - size / 2) * cell, size * cell);
                CustomMarkingCanvas.DrawTurned(handle, texture, box, Angle.FromDegrees(place.Turn), color.WithAlpha(alpha * color.A), place.Flip);
            }
        }

        foreach (var (slot, part) in _anchorChoices)
        {
            var picked = (slot, part) == PickedAnchor;
            if (BodyRigRules.IsUnderwear(slot) && !picked)
                continue;

            handle.DrawCircle(FromBody(PinOf(body, slot, part)) * cell, MathF.Max(3, cell / 3), picked ? PinPicked : PinColour, picked);
        }
    }

    /// <summary>A drag in one of the modes that move things.</summary>
    private void OnDrag(CustomMarkingStroke stroke)
    {
        if (stroke.Start)
        {
            // The other button may be pressed while one drags already.
            EndStroke();
            if (stroke.Erase)
                return;

            switch (_mode)
            {
                case StudioMode.Arrange:
                    _stroking = true;
                    _dragArt = Art.Clone();
                    break;
                case StudioMode.Clothing:
                    PickLimb(stroke.Pixel);
                    return;
                case StudioMode.Anchors:
                    if (GrabAnchor(stroke.Pixel) is not { } grabbed)
                        return;

                    PickAnchor(grabbed);
                    _dragAnchor = grabbed;
                    break;
                case StudioMode.Organs:
                    GrabOrgan(stroke.Pixel);
                    break;
            }

            _dragFrom = stroke.Pixel;
            return;
        }

        if (_dragFrom is not { } from)
            return;

        _dragged = stroke.Pixel - from;
        if (_dragArt is not { } start)
            return;

        // Always moved from where it started, so nothing pushed off the canvas on the way is lost.
        Art.Restore(start);
        MoveArt(_dragged);
    }

    /// <summary>A move in the facing shown as each facing sees it: only that one, unless all of them are arranged.</summary>
    private Vector2i[] Moves(Vector2i by)
    {
        var moves = new Vector2i[BodyRigRules.Facings];
        for (var f = 0; f < moves.Length; f++)
        {
            moves[f] = f == Facing || _allFacings.Pressed ? StudioBody.Seen(by, Facing, f) : Vector2i.Zero;
        }

        return moves;
    }

    /// <summary>Moves the art in the facings that are arranged.</summary>
    private void MoveArt(Vector2i by)
    {
        var moves = Moves(by);
        for (var f = 0; f < moves.Length; f++)
        {
            if (moves[f] == Vector2i.Zero)
                continue;

            if (_layer == ArtLayer.Erase)
                Art.ShiftErase(f, moves[f].X, moves[f].Y);
            else
                Art.Shift(_frame, f, moves[f].X, moves[f].Y);
        }
    }

    /// <summary>Moves the art in the facings that are arranged by so much, as one step.</summary>
    private void ArrangeBy(Vector2i by)
    {
        EndStroke();
        _movedBy = by;
        MoveArt(by);
        Commit();
    }

    /// <summary>Whether moving a part that shows nothing in this facing moves something all the same.</summary>
    private bool MovesMore(int index)
    {
        var body = _doc.Body!;
        var part = body.Parts[index];
        return body.Animations.Exists(animation => animation.Frames.Exists(frame => frame.Get(index)?.Pixels != null))
               || _withAttached.Pressed
               && (StudioBody.Subtree(body, index).Count > 1
                   || BodyRigRules.TakesAnchor(part, BodyRigAnchorSlot.Hand)
                   || BodyRigRules.TakesAnchor(part, BodyRigAnchorSlot.Mount));
    }

    /// <summary>Moves what hangs from a part whose art was moved, and the items and gear on them.</summary>
    private void MoveAttached(BodyRigData body, int index, Vector2i by)
    {
        if (!_withAttached.Pressed)
            return;

        var moves = Moves(by);
        var attached = StudioBody.Subtree(body, index);
        attached.Remove(index);
        StudioBody.Move(body, attached, moves);
        StudioBody.MoveAnchors(body, index, moves);
    }

    /// <summary>Puts what was dragged where it was let go. Art that was moved goes in with the stroke.</summary>
    private void EndDrag()
    {
        if (_dragFrom == null)
            return;

        var by = _dragged;
        if (_mode == StudioMode.Organs)
            DropOrgan(_dragFrom.Value + by, by != Vector2i.Zero);

        var anchor = _dragAnchor;
        var frame = _mode == StudioMode.Frame;
        _movedBy = _dragArt != null ? by : null;
        _dragFrom = null;
        _dragArt = null;
        _dragAnchor = null;
        _dragged = Vector2i.Zero;
        if (by == Vector2i.Zero)
            return;

        if (anchor is { } moved)
            MoveAnchor(moved, by);
        else if (frame)
            EditBody(body => StudioBody.MoveFrame(body, body.FrameX + by.X, body.FrameY + by.Y));
    }

    /// <summary>An arrow key: nudges the art, the picked anchor or the frame. False where arrows do nothing.</summary>
    private bool Arrow(int dx, int dy)
    {
        switch (_mode)
        {
            case StudioMode.Arrange:
                ArrangeBy(new Vector2i(dx, dy));
                return true;
            case StudioMode.Anchors when PickedAnchor is { } anchor:
                MoveAnchor(anchor, new Vector2i(dx, dy));
                return true;
            case StudioMode.Frame:
                EditBody(body => StudioBody.MoveFrame(body, body.FrameX + dx, body.FrameY + dy));
                return true;
            default:
                return false;
        }
    }

    /// <summary>The anchor whose pin is nearest a pixel, the one picked first when they lie together.</summary>
    private (BodyRigAnchorSlot, int)? GrabAnchor(Vector2i pixel)
    {
        if (_doc.Body is not { } body)
            return null;

        (BodyRigAnchorSlot, int)? nearest = null;
        var best = GrabRange;
        foreach (var choice in _anchorChoices)
        {
            if (BodyRigRules.IsUnderwear(choice.Slot) && choice != PickedAnchor)
                continue;

            var distance = (FromBody(PinOf(body, choice.Slot, choice.Part)) - new Vector2(pixel.X + 0.5f, pixel.Y + 0.5f)).Length();
            if (choice == PickedAnchor)
                distance -= 0.5f;

            if (distance >= best)
                continue;

            best = distance;
            nearest = choice;
        }

        return nearest;
    }

    /// <summary>The top marking or part drawn at a pixel of the canvas, or the body where there is none.</summary>
    private StudioPick LayerAt(Vector2i pixel)
    {
        if (MarkingAt(pixel, false) is { } over)
            return StudioPick.Marking(over);

        if (ShownBody is { } body)
        {
            var at = Art.Size == body.Canvas ? pixel : pixel + new Vector2i(body.FrameX, body.FrameY);
            var order = CustomMarkingSystem.RigOrder(body, Facing);
            for (var i = order.Length - 1; i >= 0; i--)
            {
                if (!_hidden.Contains(order[i]) && CustomMarkingArt.InFrame(at.X, at.Y, body.Canvas)
                    && BodyRigRules.Opaque(body.Parts[order[i]], body.Canvas, Facing, at.X, at.Y))
                    return StudioPick.Part(order[i]);
            }
        }

        return MarkingAt(pixel, true) is { } behind ? StudioPick.Marking(behind) : StudioPick.Body;
    }

    /// <summary>The marking drawn last at a pixel, among those behind the body or those over it.</summary>
    private int? MarkingAt(Vector2i pixel, bool behind)
    {
        for (var i = _doc.Markings.Count - 1; i >= 0; i--)
        {
            var marking = _doc.Markings[i];
            if (marking.Art is not { } art || behind != (marking.PlacementAt(Facing) == CustomMarkingPlacement.Behind) || _hiddenMarkings.Contains(marking.Key))
                continue;

            var at = pixel;
            if (_doc.Body is { } body && art.Size != Art.Size)
            {
                var frame = new Vector2i(body.FrameX, body.FrameY);
                at = art.Size < Art.Size ? pixel - frame : pixel + frame;
            }

            if (CustomMarkingArt.InFrame(at.X, at.Y, art.Size) && art.GetPixel(0, Facing, at.X, at.Y).A != 0)
                return marking.Key;
        }

        return null;
    }
}
