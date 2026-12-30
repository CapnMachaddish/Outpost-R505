using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceProtogen.UI;

/// <summary>What gives a visor its outline.</summary>
public enum WGVisorBase : byte
{
    /// <summary>The head of the species, with the outline the editor makes.</summary>
    Head,

    /// <summary>Nothing: a head of the species that has no place for one.</summary>
    Bare,

    /// <summary>A part of a custom body, drawn in the character studio.</summary>
    Part,

    /// <summary>Nothing: a custom body without a visor.</summary>
    None,
}

/// <summary>
/// The Visor tab of the character creator, or the Screen tab of an IPC: the shape of a visor, its screen, and a face for every mood. It works on a
/// <see cref="WGVisorDesign"/> and hands out the line that <see cref="WGVisorCode"/> writes for it.
/// </summary>
public sealed partial class WGVisorEditor : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The visor changed. Empty when the player went back to the one their marking draws.</summary>
    public event Action<string>? OnChanged;

    /// <summary>The character should be drawn again, in a mood. A drag on a slider asks for it a few times a second.</summary>
    public event Action<ProtoId<WGVisorMoodPrototype>>? OnPreview;

    /// <summary>The player wants to draw the visor of their custom body. Without a handler there is no button for it.</summary>
    public event Action? OnOpenStudio;

    private const float PreviewTime = 0.12f;
    private const int StepButtons = 3;

    /// <summary>The least height at which the moods stay in sight while the rest scrolls.</summary>
    private const float PinnedHeight = 520;

    private static readonly Color Changed = Color.FromHex("#7fe0ff");

    private readonly (string, object) _kind;
    private readonly string _start;
    private readonly List<WGVisorMoodPrototype> _moods;
    private readonly WGVisorView _view;
    private readonly CheckBox _own;
    private readonly WGWarnButton _reset;
    private readonly RichTextLabel _note;
    private readonly Control _top;
    private readonly Control _scrolled;
    private readonly Control _cards;
    private readonly Control _shapeCard;
    private readonly Control _drawnCard;
    private readonly Button _openStudio;
    private readonly Label _faceTitle;
    private readonly Label _faceState;
    private readonly OptionButton _copyFrom;
    private readonly Control _pairRow;
    private Control _motionRow = default!;
    private readonly List<(WGVisorMoodPrototype Mood, ContainerButton Button, Label Icon)> _moodButtons = new();
    private readonly List<Button> _partButtons = new();
    private readonly List<Button> _sideButtons = new();
    private readonly List<(string Glyph, WGVisorShapeButton Button)> _glyphs = new();
    private readonly List<(string Outline, WGVisorShapeButton Button)> _outlines = new();

    /// <summary>What puts each control to the value it stands for.</summary>
    private readonly List<Action<WGVisorDesign>> _syncs = new();

    private WGVisorDesign? _design;

    /// <summary>The visor that was switched off, for switching it back on.</summary>
    private WGVisorDesign? _kept;

    private string _code = string.Empty;
    private Color _skin = Color.White;
    private WGVisorBase _base;
    private WGVisorHeadPrototype? _head;
    private WGVisorBody? _body;
    private WGVisorMoodPrototype _mood;
    private int _part;

    /// <summary>Whether a glyph is picked for the second of a pair.</summary>
    private bool _second;

    private bool _syncing;
    private float? _previewIn;

    /// <param name="visor">The visor of the character's body.</param>
    public WGVisorEditor(WGProtogenVisorComponent visor)
    {
        IoCManager.InjectDependencies(this);
        _kind = WGVisorHeads.Name(visor.Kind);
        _start = visor.Start;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;
        VerticalExpand = true;

        // A monitor that is shut down says so itself, whatever its owner made.
        _moods = WGVisorCode.Moods(_prototypes).Where(mood => visor.Kind != WGVisorKind.Screen || mood.ID != visor.DarkMood).ToList();
        _mood = _moods[0];
        _view = new WGVisorView { HorizontalExpand = true };
        // Only some species have a marking that is a visor.
        var tooltip = visor.Art.Count + visor.Replaces.Count > 0 ? "wg-visor-own-tooltip" : "wg-visor-own-tooltip-bare";
        _own = new CheckBox { Name = "OwnVisor", Text = Loc.GetString("wg-visor-own", _kind), ToolTip = Loc.GetString(tooltip, _kind), HorizontalExpand = true };
        _own.OnToggled += args => SwitchOwn(args.Pressed);
        _note = new RichTextLabel { Name = "VisorNote", HorizontalExpand = true };

        _reset = new WGWarnButton { Text = Loc.GetString("wg-visor-reset"), Warning = Loc.GetString("wg-visor-reset-warning") };
        _reset.OnConfirmed += _ => Restart();
        _top = Card(Row(_own, _reset), _note, _view, BuildMoods());

        _faceTitle = new Label { StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } };
        _faceState = new Label { StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel }, VAlign = Label.VAlignMode.Center, HorizontalExpand = true, ClipText = true };
        _copyFrom = new OptionButton { MinWidth = 140 };
        _pairRow = BuildSides();
        _shapeCard = BuildShape();
        _openStudio = new Button { Text = Loc.GetString("wg-visor-open-studio"), ToolTip = Loc.GetString("wg-visor-open-studio-tooltip", _kind) };
        _openStudio.OnPressed += _ => OnOpenStudio?.Invoke();
        _drawnCard = Card(
            Row(Heading("wg-visor-shape"), _openStudio),
            new RichTextLabel { Text = Loc.GetString("wg-visor-drawn", _kind), HorizontalExpand = true });
        var cards = Column(BuildFace(), _shapeCard, _drawnCard, BuildScreen());
        cards.SeparationOverride = 8;
        _cards = cards;
        var scrolled = Column(_top, _cards);
        scrolled.SeparationOverride = 8;
        _scrolled = scrolled;
        AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _scrolled } });
        Sync();
    }

    /// <summary>Keeps the moods above what scrolls, or has them scroll along where that would leave no room for the rest.</summary>
    private void PinMoods()
    {
        var pinned = Size.Y >= PinnedHeight;
        if (pinned == (_top.Parent == this))
            return;

        _top.Orphan();
        if (pinned)
            AddChild(_top);
        else
            _scrolled.AddChild(_top);
        _top.SetPositionFirst();
    }

    /// <summary>Shows a character's visor.</summary>
    /// <param name="on">What gives it its outline.</param>
    /// <param name="head">The head of the species it is on, if that has a place for it.</param>
    /// <param name="body">The custom body it is on, if that is here.</param>
    public void SetVisor(string code, Color skin, WGVisorBase on, WGVisorHeadPrototype? head, WGVisorBody? body)
    {
        _skin = skin;
        _base = on;
        _head = head;
        _body = body;
        _note.Text = Loc.GetString(on switch
        {
            WGVisorBase.None => "wg-visor-note-body",
            WGVisorBase.Bare => "wg-visor-note-head",
            _ => "wg-visor-note",
        }, _kind);
        // What comes back after a change here is what this already shows.
        if (code != _code)
        {
            _code = code;
            _kept = null;
            _design = WGVisorCode.Read(code, _prototypes);
        }

        Sync();
    }

    /// <summary>Forgets the visor that was switched off, for another character.</summary>
    public void Forget()
    {
        _kept = null;
    }

    /// <summary>The mood the character should be shown in.</summary>
    public ProtoId<WGVisorMoodPrototype> Mood => _mood.ID;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        PinMoods();
        if (_previewIn is not { } left)
            return;

        _previewIn = left - args.DeltaSeconds;
        if (_previewIn > 0f)
            return;

        _previewIn = null;
        OnPreview?.Invoke(Mood);
    }

    /// <summary>What a new one looks like on this species.</summary>
    private WGVisorDesign Fresh()
    {
        return WGVisorCode.Read(_start, _prototypes) ?? new WGVisorDesign();
    }

    private void SwitchOwn(bool on)
    {
        if (on)
        {
            _design = _kept ?? Fresh();
        }
        else
        {
            _kept = _design;
            _design = null;
        }

        Save();
    }

    private void Restart()
    {
        if (_design == null)
            return;

        _design = Fresh();
        Save();
    }

    /// <summary>Changes the visor, unless a control only took on its value.</summary>
    private void Edit(Action<WGVisorDesign> change)
    {
        if (_syncing || _design == null)
            return;

        change(_design);
        Save();
    }

    /// <summary>Changes the face of the mood shown, which is the player's own from then on.</summary>
    private void EditFace(Action<WGVisorFace> change)
    {
        Edit(design =>
        {
            if (!design.Faces.TryGetValue(_mood.ID, out var face))
            {
                face = design.FaceOf(_mood, _prototypes).Copy();
                design.Faces[_mood.ID] = face;
            }

            change(face);
        });
    }

    private void EditPart(Action<WGVisorPart> change)
    {
        EditFace(face => change(face.Parts[_part]));
    }

    private void Save()
    {
        _code = _design == null ? string.Empty : WGVisorCode.Write(_design, _prototypes);
        Sync();
        OnChanged?.Invoke(_code);
        _previewIn ??= PreviewTime;
    }

    private void Sync()
    {
        _syncing = true;
        _own.Pressed = _design != null;
        _reset.Disabled = _design == null;
        _cards.Visible = _design != null;
        _shapeCard.Visible = _base is WGVisorBase.Head or WGVisorBase.Bare;
        _drawnCard.Visible = !_shapeCard.Visible;
        _openStudio.Visible = OnOpenStudio != null;
        _view.Visible = _base != WGVisorBase.Bare;
        _view.Show(_design, _mood, _skin, _head, _body);
        foreach (var (mood, button, icon) in _moodButtons)
        {
            button.Pressed = mood == _mood;
            icon.FontColorOverride = _design?.Faces.ContainsKey(mood.ID) == true ? Changed : Color.White;
        }

        _faceTitle.Text = Loc.GetString("wg-visor-face", ("mood", NameOf(_mood)));
        if (_design is { } design)
        {
            _faceState.Text = StateOf(design);
            var part = design.FaceOf(_mood, _prototypes).Part(_part);
            // At rest it moves as the screen does.
            _motionRow.Visible = _mood != _moods[0];
            _pairRow.Visible = part.Pair && !part.Even;
            _second &= _pairRow.Visible;
            for (var i = 0; i < _partButtons.Count; i++)
            {
                _partButtons[i].Pressed = i == _part;
            }

            _sideButtons[0].Pressed = !_second;
            _sideButtons[1].Pressed = _second;
            var picked = _second && part.Other.Length > 0 ? part.Other : part.Shape;
            foreach (var (glyph, button) in _glyphs)
            {
                button.Picked = glyph == picked;
            }

            foreach (var (outline, button) in _outlines)
            {
                button.Picked = outline == design.Outline;
            }

            foreach (var sync in _syncs)
            {
                sync(design);
            }
        }

        _syncing = false;
    }

    private string StateOf(WGVisorDesign design)
    {
        if (design.Faces.ContainsKey(_mood.ID))
            return Loc.GetString("wg-visor-face-own");

        return _mood.Like is { } like && design.Faces.ContainsKey(like) && _prototypes.TryIndex(like, out var other)
            ? Loc.GetString("wg-visor-face-like", ("mood", NameOf(other)))
            : Loc.GetString("wg-visor-face-default");
    }

    private static string NameOf(WGVisorMoodPrototype mood)
    {
        return mood.Label is { } label ? Loc.GetString(label) : mood.ID;
    }

    private Control BuildMoods()
    {
        var grid = Flow(2);
        grid.Justification = WrapContainer.ItemJustification.Center;
        foreach (var mood in _moods)
        {
            var icon = WGFontAwesome.Label(mood.Icon, 14);
            icon.HorizontalAlignment = HAlignment.Center;
            var button = new ContainerButton
            {
                Name = $"Mood{mood.ID}",
                StyleClasses = { ContainerButton.StyleClassButton },
                ToggleMode = true,
                ToolTip = NameOf(mood),
                MinWidth = 34,
                Children = { icon },
            };
            button.OnPressed += _ =>
            {
                _mood = mood;
                Sync();
                OnPreview?.Invoke(Mood);
            };
            _moodButtons.Add((mood, button, icon));
            grid.AddChild(button);
        }

        return grid;
    }

    private Control BuildFace()
    {
        for (var i = 0; i < _moods.Count; i++)
        {
            _copyFrom.AddItem(NameOf(_moods[i]), i);
        }

        _copyFrom.OnItemSelected += args => _copyFrom.SelectId(args.Id);
        var copy = new Button { Name = "CopyFace", Text = Loc.GetString("wg-visor-copy"), ToolTip = Loc.GetString("wg-visor-copy-tooltip") };
        copy.OnPressed += _ =>
        {
            var from = _moods[_copyFrom.SelectedId];
            Edit(design => design.Faces[_mood.ID] = design.FaceOf(from, _prototypes).Copy());
        };
        var reset = new Button { Name = "ResetFace", Text = Loc.GetString("wg-visor-face-reset"), ToolTip = Loc.GetString("wg-visor-face-reset-tooltip") };
        reset.OnPressed += _ => Edit(design => design.Faces.Remove(_mood.ID));
        _syncs.Add(design => reset.Disabled = !design.Faces.ContainsKey(_mood.ID));

        var parts = Flow(8);
        for (var i = 0; i < WGVisorFace.PartCount; i++)
        {
            var part = i;
            _partButtons.Add(Choice($"wg-visor-part-{i}", () =>
            {
                _part = part;
                _second = false;
                Sync();
            }));
            parts.AddChild(_partButtons[i]);
        }

        var glyphs = Column(GlyphButton(string.Empty, new List<string>(), Loc.GetString("wg-visor-glyph-none")));
        foreach (var group in Enum.GetValues<WGVisorGlyphGroup>())
        {
            var grid = Flow(2);
            foreach (var glyph in _prototypes.EnumeratePrototypes<WGVisorGlyphPrototype>().Where(glyph => glyph.Group == group).OrderBy(glyph => glyph.Order))
            {
                grid.AddChild(GlyphButton(glyph.ID, glyph.Rows, Loc.GetString(glyph.Name)));
            }

            glyphs.AddChild(grid);
        }

        _motionRow = BuildMotion();
        return Card(
            Row(_faceTitle, _faceState),
            Flow(8, FieldLabel("wg-visor-copy-from"), _copyFrom, copy, reset),
            parts,
            Flow(
                8,
                PartCheck("wg-visor-pair", part => part.Pair, (part, on) => part.Pair = on),
                PartCheck("wg-visor-even", part => part.Even, (part, on) => part.Even = on),
                PartCheck("wg-visor-part-glow", part => part.Glow, (part, on) => part.Glow = on)),
            _pairRow,
            glyphs,
            PartSlider("wg-visor-size", WGVisorPart.SizeRange, part => part.Size, (part, value) => part.Size = value, value => Percent(value * 10)),
            PartSlider("wg-visor-spacing", WGVisorPart.SpacingRange, part => part.Spacing, (part, value) => part.Spacing = value),
            PartSlider("wg-visor-part-side", WGVisorPart.SideRange, part => part.Side, (part, value) => part.Side = value),
            PartSlider("wg-visor-part-drop", WGVisorPart.DropRange, part => part.Drop, (part, value) => part.Drop = value),
            PartSlider("wg-visor-turn", WGVisorPart.TurnRange, part => part.Turn, (part, value) => part.Turn = value,
                value => Loc.GetString("wg-visor-degrees", ("value", value * 10))),
            OwnColor("wg-visor-part-color",
                design => Part(design).Color,
                design => design.MoodColors && _mood.Color is { } mood ? mood : design.Face,
                color => EditPart(part => part.Color = color)),
            OwnColor("wg-visor-face-screen",
                design => design.FaceOf(_mood, _prototypes).Screen,
                design => design.Screen,
                color => EditFace(face => face.Screen = color)),
            _motionRow);
    }

    /// <summary>The idle animation of the mood shown, for one that has its own.</summary>
    private Control BuildMotion()
    {
        var own = new CheckBox { Name = "OwnMotion", Text = Loc.GetString("wg-visor-face-idle"), ToolTip = Loc.GetString("wg-visor-face-idle-tooltip") };
        own.OnToggled += args => EditFace(face => face.Motion = args.Pressed ? _design!.MotionOf(_mood, _prototypes) : null);
        var controls = MotionControls("Face", design => design.MotionOf(_mood, _prototypes), (_, motion) => EditFace(face => face.Motion = motion), true);
        _syncs.Add(design =>
        {
            own.Pressed = design.FaceOf(_mood, _prototypes).Motion != null;
            controls.Visible = own.Pressed;
        });
        return Column(own, controls);
    }

    /// <summary>What a screen does while nothing happens, how fast and how much of it.</summary>
    /// <param name="edits">Whether setting it already goes through an edit of its own.</param>
    private Control MotionControls(string name, Func<WGVisorDesign, WGVisorMotion> get, Action<WGVisorDesign, WGVisorMotion> set, bool edits = false)
    {
        var idle = new OptionButton { Name = $"{name}Idle", MinWidth = 160, ToolTip = Loc.GetString("wg-visor-idle-tooltip") };
        foreach (var kind in Enum.GetValues<WGVisorIdle>())
        {
            idle.AddItem(Loc.GetString($"wg-visor-idle-{kind.ToString().ToLowerInvariant()}"), (int) kind);
        }

        idle.OnItemSelected += args => Set(motion => motion with { Idle = (WGVisorIdle) args.Id });
        var speed = Steps("wg-visor-speed", motion => motion.Speed, (motion, value) => motion with { Speed = value });
        var strength = Steps("wg-visor-strength", motion => motion.Strength, (motion, value) => motion with { Strength = value });
        _syncs.Add(design =>
        {
            var motion = get(design);
            idle.SelectId((int) motion.Idle);
            speed.Visible = strength.Visible = motion.Idle != WGVisorIdle.None;
        });
        return Column(Row(FieldLabel("wg-visor-idle"), idle), speed, strength);

        void Set(Func<WGVisorMotion, WGVisorMotion> change)
        {
            if (_syncing || _design == null)
                return;

            var motion = change(get(_design));
            if (edits)
                set(_design, motion);
            else
                Edit(design => set(design, motion));
        }

        Control Steps(string text, Func<WGVisorMotion, int> value, Func<WGVisorMotion, int, WGVisorMotion> put)
        {
            var row = Flow(8, FieldLabel(text));
            for (var i = 1; i <= StepButtons; i++)
            {
                var step = i;
                var button = Choice($"{text}-{i}", () => Set(motion => put(motion, step)));
                button.Name = $"{name}{text}-{i}";
                _syncs.Add(design => button.Pressed = value(get(design)) == step);
                row.AddChild(button);
            }

            return row;
        }
    }

    private WGVisorPart Part(WGVisorDesign design)
    {
        return design.FaceOf(_mood, _prototypes).Part(_part);
    }

    private Control BuildSides()
    {
        var row = Flow(8);
        foreach (var second in new[] { false, true })
        {
            var button = Choice(second ? "wg-visor-second" : "wg-visor-first", () =>
            {
                _second = second;
                Sync();
            });
            _sideButtons.Add(button);
            row.AddChild(button);
        }

        return row;
    }

    private Control GlyphButton(string glyph, List<string> rows, string name)
    {
        var button = new WGVisorShapeButton(rows, name) { Name = $"Glyph{glyph}", HorizontalAlignment = HAlignment.Left };
        button.OnPicked += () => EditPart(part =>
        {
            if (_second)
                part.Other = glyph;
            else
                part.Shape = glyph;
        });
        _glyphs.Add((glyph, button));
        return button;
    }

    private Control BuildShape()
    {
        var outlines = Flow(2);
        foreach (var outline in _prototypes.EnumeratePrototypes<WGVisorOutlinePrototype>().OrderBy(outline => outline.Order))
        {
            var button = new WGVisorShapeButton(WGVisorShapeButton.RowsOf(outline), Loc.GetString(outline.Name)) { Name = outline.ID };
            button.OnPicked += () => Edit(design => design.Outline = outline.ID);
            _outlines.Add((outline.ID, button));
            outlines.AddChild(button);
        }

        var reset = new Button { Text = Loc.GetString("wg-visor-shape-reset") };
        reset.OnPressed += _ => Edit(design =>
        {
            var fresh = Fresh();
            design.Outline = fresh.Outline;
            design.Width = fresh.Width;
            design.Height = fresh.Height;
            design.Side = fresh.Side;
            design.Drop = fresh.Drop;
            design.Tilt = fresh.Tilt;
            design.Curve = fresh.Curve;
            design.Wrap = fresh.Wrap;
        });

        return Card(
            Row(Heading("wg-visor-shape"), reset),
            outlines,
            SliderRow("wg-visor-width", WGVisorDesign.WidthRange, design => design.Width, (design, value) => design.Width = value, Percent),
            SliderRow("wg-visor-height", WGVisorDesign.HeightRange, design => design.Height, (design, value) => design.Height = value, Percent),
            SliderRow("wg-visor-wrap", WGVisorDesign.WrapRange, design => design.Wrap, (design, value) => design.Wrap = value, Percent),
            SliderRow("wg-visor-side", WGVisorDesign.SideRange, design => design.Side, (design, value) => design.Side = value),
            SliderRow("wg-visor-drop", WGVisorDesign.DropRange, design => design.Drop, (design, value) => design.Drop = value),
            SliderRow("wg-visor-tilt", WGVisorDesign.TiltRange, design => design.Tilt, (design, value) => design.Tilt = value),
            SliderRow("wg-visor-curve", WGVisorDesign.CurveRange, design => design.Curve, (design, value) => design.Curve = value));
    }

    private Control BuildScreen()
    {
        var material = new OptionButton { Name = "Material", MinWidth = 160, ToolTip = Loc.GetString("wg-visor-material-tooltip") };
        foreach (var kind in Enum.GetValues<WGVisorMaterial>())
        {
            material.AddItem(Loc.GetString($"wg-visor-material-{kind.ToString().ToLowerInvariant()}"), (int) kind);
        }

        material.OnItemSelected += args => Edit(design => design.Material = (WGVisorMaterial) args.Id);
        _syncs.Add(design => material.SelectId((int) design.Material));

        var reset = new Button { Text = Loc.GetString("wg-visor-screen-reset") };
        reset.OnPressed += _ => Edit(design =>
        {
            var fresh = Fresh();
            design.Screen = fresh.Screen;
            design.Face = fresh.Face;
            design.RimColor = fresh.RimColor;
            design.Rim = fresh.Rim;
            design.MoodColors = fresh.MoodColors;
            design.Shine = fresh.Shine;
            design.Scanlines = fresh.Scanlines;
            design.Pixel = fresh.Pixel;
            design.Blink = fresh.Blink;
            design.Idle = fresh.Idle;
            design.Speed = fresh.Speed;
            design.Strength = fresh.Strength;
            design.Material = fresh.Material;
            design.Glow = fresh.Glow;
        });

        return Card(
            Row(Heading("wg-visor-screen"), reset),
            Row(FieldLabel("wg-visor-material"), material),
            ColorRow("wg-visor-screen-color", design => design.Screen, (design, color) => design.Screen = color),
            ColorRow("wg-visor-face-color", design => design.Face, (design, color) => design.Face = color),
            Check("wg-visor-mood-colors", design => design.MoodColors, (design, on) => design.MoodColors = on),
            ColorRow("wg-visor-rim-color", design => design.RimColor, (design, color) => design.RimColor = color),
            SliderRow("wg-visor-rim", WGVisorDesign.RimRange, design => design.Rim, (design, value) => design.Rim = value),
            SliderRow("wg-visor-shine", WGVisorDesign.ShineRange, design => design.Shine, (design, value) => design.Shine = value),
            SliderRow("wg-visor-scanlines", WGVisorDesign.ScanlineRange, design => design.Scanlines, (design, value) => design.Scanlines = value),
            SliderRow("wg-visor-pixel", WGVisorDesign.PixelRange, design => design.Pixel, (design, value) => design.Pixel = value),
            Flow(
                8,
                Check("wg-visor-blink", design => design.Blink, (design, on) => design.Blink = on),
                Check("wg-visor-glow", design => design.Glow, (design, on) => design.Glow = on)),
            MotionControls(
                "Rest",
                design => new WGVisorMotion(design.Idle, design.Speed, design.Strength),
                (design, motion) => (design.Idle, design.Speed, design.Strength) = motion));
    }

    private Control PartSlider(string text, WGVisorRange range, Func<WGVisorPart, int> get, Action<WGVisorPart, int> set, Func<int, string>? show = null)
    {
        return SliderRow(text, range, design => get(Part(design)), (_, value) => EditPart(part => set(part, value)), show, true);
    }

    /// <summary>A slider for one number of the visor.</summary>
    /// <param name="edits">Whether setting it already goes through an edit of its own.</param>
    private Control SliderRow(
        string text,
        WGVisorRange range,
        Func<WGVisorDesign, int> get,
        Action<WGVisorDesign, int> set,
        Func<int, string>? show = null,
        bool edits = false)
    {
        var value = new Label { MinWidth = 44, Align = Label.AlignMode.Right, VAlign = Label.VAlignMode.Center };
        var slider = new Slider
        {
            Name = text,
            MinValue = range.Min,
            MaxValue = range.Max,
            Rounded = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        slider.OnValueChanged += _ =>
        {
            var picked = (int) MathF.Round(slider.Value);
            if (_syncing || _design == null || picked == get(_design))
                return;

            if (edits)
                set(_design, picked);
            else
                Edit(design => set(design, picked));
        };
        _syncs.Add(design =>
        {
            var now = get(design);
            slider.SetValueWithoutEvent(now);
            value.Text = show?.Invoke(now) ?? now.ToString();
        });
        return Row(FieldLabel(text), slider, value);
    }

    private static string Percent(int value)
    {
        return Loc.GetString("wg-visor-percent", ("value", value));
    }

    private Control PartCheck(string text, Func<WGVisorPart, bool> get, Action<WGVisorPart, bool> set)
    {
        var box = new CheckBox { Name = text, Text = Loc.GetString(text) };
        box.OnToggled += args => EditPart(part => set(part, args.Pressed));
        _syncs.Add(design => box.Pressed = get(Part(design)));
        return box;
    }

    private Control Check(string text, Func<WGVisorDesign, bool> get, Action<WGVisorDesign, bool> set)
    {
        var box = new CheckBox { Name = text, Text = Loc.GetString(text) };
        box.OnToggled += args => Edit(design => set(design, args.Pressed));
        _syncs.Add(design => box.Pressed = get(design));
        return box;
    }

    private Control ColorRow(string text, Func<WGVisorDesign, Color> get, Action<WGVisorDesign, Color> set)
    {
        var picker = new WolfgateColorPicker(false);
        picker.OnColorChanged += color => Edit(design => set(design, color.WithAlpha(1f)));
        _syncs.Add(design => picker.Color = get(design));
        return Row(FieldLabel(text), picker);
    }

    /// <summary>A color that is only there when the player ticks its box.</summary>
    private Control OwnColor(string text, Func<WGVisorDesign, Color?> get, Func<WGVisorDesign, Color> fallback, Action<Color?> set)
    {
        var box = new CheckBox { Name = text, Text = Loc.GetString(text), MinWidth = 220 };
        var picker = new WolfgateColorPicker(false);
        box.OnToggled += args => set(args.Pressed ? picker.Color.WithAlpha(1f) : null);
        picker.OnColorChanged += color => set(color.WithAlpha(1f));
        _syncs.Add(design =>
        {
            box.Pressed = get(design) != null;
            picker.Visible = box.Pressed;
            picker.Color = get(design) ?? fallback(design);
        });
        return Flow(8, box, picker);
    }

    private static Button Choice(string text, Action pick)
    {
        var button = new Button
        {
            Name = text,
            Text = Loc.GetString(text),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        button.OnPressed += _ => pick();
        return button;
    }

    private static Label Heading(string text)
    {
        return new Label { Text = Loc.GetString(text), StyleClasses = { StyleWolfgate.StyleClassCreatorHeading }, HorizontalExpand = true };
    }

    private static Label FieldLabel(string text)
    {
        return new Label
        {
            Text = Loc.GetString(text),
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
            VAlign = Label.VAlignMode.Center,
            MinWidth = 130,
        };
    }

    private static BoxContainer Row(params Control[] controls)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, HorizontalExpand = true };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    /// <summary>A row that goes on below where it runs out of room.</summary>
    private static WrapContainer Flow(int separation, params Control[] controls)
    {
        var flow = new WrapContainer { SeparationOverride = separation, CrossSeparationOverride = Math.Min(separation, 4), HorizontalExpand = true };
        foreach (var control in controls)
        {
            flow.AddChild(control);
        }

        return flow;
    }

    private static BoxContainer Column(params Control[] controls)
    {
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6, HorizontalExpand = true };
        foreach (var control in controls)
        {
            column.AddChild(control);
        }

        return column;
    }

    private static PanelContainer Card(params Control[] controls)
    {
        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, HorizontalExpand = true, Children = { Column(controls) } };
    }
}
