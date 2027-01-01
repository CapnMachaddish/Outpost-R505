using System.Linq;
using System.Numerics;
using System.Threading;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client.Lobby;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Preferences;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// The character studio, opened from the character creator: the character's body and its markings as layers, drawn
/// on the character itself. The species' own body takes markings as it is; made a custom body, its parts are drawn,
/// attached and given what they do here too.
/// </summary>
public sealed partial class CharacterStudioWindow : CustomMarkingWindow
{
    private static readonly Vector2 WantedSize = new(1330, 830);
    /// <summary>Fits a 1280x720 screen at a UI scale of 1.25.</summary>
    private static readonly Vector2 SmallestSize = new(1024, 576);

    /// <summary>The width from which the hint has room beside the dolls.</summary>
    private const float HintBeside = 1180;

    /// <summary>Icons are shown at their drawn size, so that all of it fits a 1280x720 screen.</summary>
    private const int IconScale = 1;

    /// <summary>How much of the title bar the rules get for each share of the title.</summary>
    private const float RulesShare = 5;

    private const float LeftWidth = 204;

    /// <summary>The same in a window with room to spare.</summary>
    private const float LeftWidthWide = 224;

    private const float RightWidth = 376;

    /// <summary>The width that names of settings have in front of them.</summary>
    private const float FieldWidth = 112;

    private static readonly string[] FacingNames =
    {
        "wg-custom-marking-facing-south",
        "wg-custom-marking-facing-north",
        "wg-custom-marking-facing-east",
        "wg-custom-marking-facing-west",
    };

    private static readonly Direction[] Directions = { Direction.South, Direction.North, Direction.East, Direction.West };

    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IFileDialogManager _dialog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _res = default!;

    private readonly CustomMarkingSystem _markings;
    private readonly BodyRigSystem _bodies;
    private readonly LobbyUIController _lobby;
    private readonly Func<HumanoidCharacterProfile?> _profile;
    private readonly int? _slot;
    private readonly StudioDocument _doc = new();

    /// <summary>Cancelled when the window closes, along with anything it was about to do.</summary>
    private readonly CancellationTokenSource _closed = new();

    /// <summary>What the character wore that the studio opened, so what is put on elsewhere meanwhile stays on.</summary>
    private readonly HashSet<CustomMarking> _opened = new();

    private StudioPick _pick = StudioPick.Body;

    /// <summary>The character as last read; kept once the creator has moved on to another.</summary>
    private HumanoidCharacterProfile? _character;

    private bool _released;

    /// <summary>The body asked for and not here yet.</summary>
    private (string Hash, int Entry, string Name, bool Step)? _loading;

    /// <summary>Set while controls are filled in from the document, which is not the player changing it.</summary>
    private bool _filling;

    /// <summary>The body that the character wears and that couldn't be opened; it stays on until it is replaced by choice.</summary>
    private string? _unread;

    private CustomMarkingCloseWindow? _closePrompt;

    private StudioReplaceWindow? _replacePrompt;

    /// <summary>Set once the edits are saved or discarded, so closing no longer asks.</summary>
    private bool _closeConfirmed;

    /// <summary>Raised with the body the character should wear, or null for its species' own.</summary>
    public Action<string?>? OnBodyChanged;

    /// <summary>Raised with the markings the character should wear.</summary>
    public Action<List<CustomMarking>>? OnWornChanged;

    /// <summary>Raised with the organs picked for the character.</summary>
    public Action<List<WGOrganPick>>? OnOrgansChanged;

    /// <param name="profile">The character being edited, as it is now.</param>
    /// <param name="slot">The character slot what is new here is offered to, or null for every character.</param>
    public CharacterStudioWindow(Func<HumanoidCharacterProfile?> profile, int? slot = null)
    {
        IoCManager.InjectDependencies(this);
        _markings = _entMan.System<CustomMarkingSystem>();
        _bodies = _entMan.System<BodyRigSystem>();
        _samples.Whole = _bodies.WholeOf;
        _lobby = UserInterfaceManager.GetUIController<LobbyUIController>();
        _profile = profile;
        _character = profile();
        _slot = slot;

        Title = Loc.GetString("wg-character-studio-title");
        // A small screen gets a window that fits on it.
        var screen = UserInterfaceManager.RootControl.Size - new Vector2(16, 16);
        MinSize = SmallestSize;
        SetSize = Vector2.Max(SmallestSize, Vector2.Min(WantedSize, screen));

        InitializeDrawing();
        InitializeFrames();
        InitializeMovement(screen);

        // First, as the panels are filled with what these show.
        var layers = BuildLayers();
        var centre = BuildCentre();
        var columns = Row(BuildRail(), layers, centre, BuildRight());
        columns.SeparationOverride = 6;
        columns.VerticalExpand = true;
        if (_movementBeside)
            columns.AddChild(_movementPanel);

        // In the title bar, as a small screen has no height to spare for it. The title is short and takes the rest.
        var rules = Mark("rules", Warning("wg-character-studio-rules"));
        rules.HorizontalExpand = true;
        rules.SizeFlagsStretchRatio = RulesShare;
        rules.VerticalAlignment = VAlignment.Center;
        var header = TitleLabel.Parent!;
        header.AddChild(rules);
        rules.SetPositionInParent(TitleLabel.GetPositionInParent() + 1);

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                Card(BuildTopBar()),
                columns,
            },
        });

        _room = BodiesEnabled ? StudioRoom.Build : StudioRoom.Paint;
        _markings.SaveAnswered += OnMarkingSaved;
        _markings.LibraryUpdated += OnLibraryUpdated;
        _markings.ArtLoaded += OnArtLoaded;
        _bodies.SaveAnswered += OnBodySaved;
        _bodies.LibraryUpdated += OnLibraryUpdated;
        _bodies.BodyLoaded += OnBodyLoaded;
        _bodies.BodyMissing += OnBodyMissing;
        _cfg.OnValueChanged(CustomMarkingCVars.BodyReach, OnBodyReachChanged);
        WatchAdultFlags();
        _input.FirstChanceOnKeyEvent += OnKey;
        OnClose += Shutdown;

        _markings.RequestLibrary();
        if (BodiesEnabled)
            _bodies.RequestLibrary();

        OpenCharacter();
        OfferDraft();
    }

    /// <summary>Whether characters may have custom bodies on this server.</summary>
    private bool BodiesEnabled => _cfg.GetCVar(BodyRigCVars.Enabled);

    /// <summary>Most markings a character can wear, the free underwear ones not counted.</summary>
    private int MaxWorn => Math.Min(_cfg.GetCVar(CustomMarkingCVars.MaxWorn), CustomMarkingRules.MaxWornCap);

    /// <summary>Whether another marking can be opened here and worn at a placement.</summary>
    private bool HasRoom(CustomMarkingPlacement placement)
    {
        return CustomMarkingRules.HasRoom(_doc.Markings.Select(marking => marking.Placement), placement, MaxWorn);
    }

    /// <summary>The part picked, or null when something else is.</summary>
    private BodyRigPart? PickedPart =>
        _pick.Kind == StudioPickKind.Part && _doc.Body is { } body && _pick.Id < body.Parts.Count ? body.Parts[_pick.Id] : null;

    /// <summary>The marking picked, or null when something else is.</summary>
    private StudioMarking? PickedMarking => _pick.Kind == StudioPickKind.Marking ? _doc.Marking(_pick.Id) : null;

    private Color Skin => _character?.Appearance.SkinColor ?? Color.White;

    private Color Eyes => _character?.Appearance.EyeColor ?? Color.White;

    /// <summary>What is open, for the tests.</summary>
    public StudioDocument Document => _doc;

    public StudioPick Picked => _pick;

    /// <summary>Whether the creator moved on to another character, so this one's is no longer the one edited.</summary>
    public bool Released => _released;

    /// <summary>The slot of the character it was opened for, or null for one not saved yet.</summary>
    public int? Slot => _slot;

    /// <summary>
    /// The character what is saved new is offered to: the one it was opened for, or every character once the creator
    /// moved on to another, which is likelier the one it was made for.
    /// </summary>
    private int? SaveSlot => _released ? null : _slot;

    private void Shutdown()
    {
        _highlight?.Orphan();
        CloseFinds();
        _closePrompt?.Close();
        _replacePrompt?.Close();
        _browser?.Close();
        ShutdownDraft();
        _closed.Cancel();
        _markings.SaveAnswered -= OnMarkingSaved;
        _markings.LibraryUpdated -= OnLibraryUpdated;
        _markings.ArtLoaded -= OnArtLoaded;
        _bodies.SaveAnswered -= OnBodySaved;
        _bodies.LibraryUpdated -= OnLibraryUpdated;
        _bodies.BodyLoaded -= OnBodyLoaded;
        _bodies.BodyMissing -= OnBodyMissing;
        _cfg.UnsubValueChanged(CustomMarkingCVars.BodyReach, OnBodyReachChanged);
        UnwatchAdultFlags();
        _input.FirstChanceOnKeyEvent -= OnKey;
        ShutdownPreview();
        _stack.Dispose();
        _ghost?.Dispose();
        _sampler.Orphan();
    }

    /// <summary>The creator moved on to another character: what is saved from here on goes to the library only.</summary>
    public void Release()
    {
        _released = true;
        FillTopBar();
    }

    /// <summary>Reads the character again, unless the creator has moved on to another.</summary>
    private void ReadCharacter()
    {
        if (!_released)
            _character = _profile() ?? _character;
    }

    /// <summary>Opens what the character wears: its body and its markings.</summary>
    private void OpenCharacter()
    {
        foreach (var worn in _character?.CustomMarkings ?? new List<CustomMarking>())
        {
            _opened.Add(worn);
            _doc.AddMarking(new StudioMarking
            {
                Worn = worn,
                Hash = worn.Hash,
                Placement = worn.Placement,
                Sides = worn.Sides,
                Art = ReadArt(worn.Hash),
                Slot = _slot,
            }, false);
        }

        _doc.SetOrgans(_character?.InnateOrgans ?? new List<WGOrganPick>(), false);
        ReadNotes(DraftName(), true);
        if (BodiesEnabled && _character?.BodyRig is { } hash)
            LoadBody(hash, 0, string.Empty, false);

        MatchEntries();
        RebuildDolls();
        Pick(StudioPick.Body);
    }

    /// <summary>A marking's art if it is here. Otherwise asks for it, and it opens when it arrives.</summary>
    private CustomMarkingArt? ReadArt(string hash)
    {
        return _markings.TryGetArt(hash, out _) && _markings.TryReadArt(hash, out var art) ? art : null;
    }

    /// <summary>Opens a marking to draw on: one the character wears, or one added to what it wears.</summary>
    /// <param name="entry">Its library entry, or null for a new one.</param>
    /// <param name="replacing">What the character wears of it when the library doesn't hold it.</param>
    /// <param name="step">Whether it can be undone, as what is added here can; what the studio was opened on can't.</param>
    public void OpenMarking(CustomMarkingEntry? entry, CustomMarkingArt art, string name, CustomMarking? replacing = null, bool step = false)
    {
        EnterRoom(StudioRoom.Paint);
        var worn = replacing ?? entry?.ToWorn();
        foreach (var marking in _doc.Markings)
        {
            var open = entry is { } one && marking.Entry is { } other && one.Id == other.Id;
            if (!open && (worn == null || marking.Worn != worn))
                continue;

            if (marking.Art == null)
                _doc.UpdateMarking(marking.Key, m => m with { Art = art.Clone() });

            Pick(StudioPick.Marking(marking.Key));
            return;
        }

        var key = _doc.AddMarking(new StudioMarking
        {
            Entry = entry,
            Name = name,
            Placement = worn?.Placement ?? CustomMarkingPlacement.Skin,
            Sides = worn?.Sides ?? 0,
            Art = art.Clone(),
            Hash = entry?.Hash,
            Slot = _slot,
        }, step);
        SchedulePreview();
        Pick(StudioPick.Marking(key));
    }

    /// <summary>Picks a layer to work on.</summary>
    public void Pick(StudioPick pick)
    {
        EndStroke();
        StopPlaying();
        if (pick != _pick)
            _lineEnd = null;

        _pick = pick;
        if (RoomFor(pick) is var room && room != _room)
            EnterRoom(room, room == StudioRoom.Build ? StudioTab.Shape : StudioTab.None);

        CheckPick();
        LoadSketch();
        DressBody();
        Changed(false);
        FollowGarment();
    }

    /// <summary>Falls back to the body when what was picked is gone.</summary>
    private void CheckPick()
    {
        if (_pick.Kind == StudioPickKind.Part && PickedPart == null || _pick.Kind == StudioPickKind.Marking && PickedMarking == null)
            _pick = StudioPick.Body;

        CheckPose();
    }

    /// <summary>Brings everything up to date with the document.</summary>
    /// <param name="edited">Whether the character looks different now, so the dolls have to catch up.</param>
    private void Changed(bool edited = true)
    {
        // Before the panels, which show what goes with the mode.
        CheckMode();
        _filling = true;
        try
        {
            FillLayers();
            FillRoom();
            FillInspector();
            FillPoses();
            FillTopBar();
            FinishPanel();
        }
        finally
        {
            _filling = false;
        }

        FillShow();
        UpdateStack();
        UpdateDrawing();
        UpdateErrors();
        FillOrgans();
        ShowPoses();
        if (edited)
            SchedulePreview();

        FollowRoom();
    }

    /// <summary>Runs an edit of the body, unless the controls are only being filled in from it.</summary>
    private void EditBody(Action<BodyRigData> edit)
    {
        if (_filling || _doc.Body == null)
            return;

        EndStroke();
        _doc.EditBody(edit);
        AfterEdit();
    }

    /// <summary>Runs an edit of the picked part.</summary>
    private void EditPart(Action<BodyRigPart> edit)
    {
        if (PickedPart != null)
            EditBody(body => edit(body.Parts[_pick.Id]));
    }

    /// <summary>Runs an edit of the picked marking.</summary>
    private void EditMarking(Func<StudioMarking, StudioMarking> edit)
    {
        if (_filling || PickedMarking == null)
            return;

        EndStroke();
        _doc.EditMarking(_pick.Id, edit);
        AfterEdit();
    }

    /// <summary>The document changed by something other than drawing, so what is drawn on may have too.</summary>
    private void AfterEdit()
    {
        CheckPick();
        LoadSketch();
        Changed();
        if ((_doc.Body != null) != _dollsCustom)
            RebuildDolls();
    }

    private void Undo()
    {
        EndStroke();
        var before = _doc.Body;
        Step(_doc.Undo(), before);
    }

    private void Redo()
    {
        EndStroke();
        var before = _doc.Body;
        Step(_doc.Redo(), before);
    }

    /// <param name="before">The body before the step, to keep the parts hidden while it has the same ones.</param>
    private void Step(bool taken, BodyRigData? before)
    {
        if (!taken)
            return;

        if (!StudioBody.SameParts(before, _doc.Body))
            _hidden.Clear();

        // A library entry may have gone since the step that comes back.
        MatchEntries();
        AfterEdit();
        // Answers are no steps, so those given to the body as it was changed are on the saved one now.
        KeepNotes(false);
    }

    #region Building blocks

    private static Label Heading(string loc)
    {
        return new Label { Text = Loc.GetString(loc), StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } };
    }

    private static Label FieldLabel(string loc)
    {
        return new Label
        {
            Text = Loc.GetString(loc),
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
    }

    /// <summary>Text that wraps, for a sentence that would otherwise stretch the window.</summary>
    private static RichTextLabel Note(string loc)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(Loc.GetString(loc));
        return label;
    }

    /// <summary>A line in red, which shows whole when pointed at if it doesn't fit.</summary>
    private static StudioText Warning(string loc)
    {
        return new StudioText(true) { Text = Loc.GetString(loc), StyleClasses = { "Danger" } };
    }

    /// <summary>Groups controls using the character creator's inset panels.</summary>
    private static PanelContainer Card(Control content)
    {
        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorGroup }, Children = { content } };
    }

    public static BoxContainer Row(params Control[] children)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        foreach (var child in children)
        {
            row.AddChild(child);
        }

        return row;
    }

    private static BoxContainer Column(params Control[] children)
    {
        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        foreach (var child in children)
        {
            column.AddChild(child);
        }

        return column;
    }

    /// <summary>A control with its name in front.</summary>
    private static BoxContainer Field(string loc, Control control)
    {
        control.HorizontalExpand = true;
        return Row(FieldName(loc), control);
    }

    /// <summary>The name in front of a control, as wide as the others.</summary>
    private static Label FieldName(string loc)
    {
        var label = FieldLabel(loc);
        label.MinWidth = FieldWidth;
        return label;
    }

    private static Button TextButton(string loc, Action pressed)
    {
        var button = new Button { Text = Loc.GetString(loc) };
        button.OnPressed += _ => pressed();
        return button;
    }

    private static CheckBox Check(string loc, string tooltip, bool pressed, Action<bool> toggled)
    {
        var box = new CheckBox { Text = Loc.GetString(loc), ToolTip = Loc.GetString(tooltip), Pressed = pressed };
        box.OnToggled += args => toggled(args.Pressed);
        return box;
    }

    /// <summary>A whole number in a box with buttons either side.</summary>
    private static SpinBox Number(int min, int max, Action<int> changed)
    {
        var box = new SpinBox { IsValid = value => value >= min && value <= max };
        box.InitDefaultButtons();
        box.ValueChanged += args =>
        {
            // The box says so of values it doesn't take, too.
            if (args.Value >= min && args.Value <= max)
                changed(args.Value);
        };
        return box;
    }

    /// <summary>Lists an enum's values; every enum listed here is byte-backed.</summary>
    private static OptionButton Options<T>(string prefix, Action<T> picked) where T : struct, Enum
    {
        var button = new OptionButton();
        foreach (var value in Enum.GetValues<T>())
        {
            button.AddItem(Loc.GetString($"{prefix}-{value.ToString().ToLowerInvariant()}"), (byte) (object) value);
        }

        button.OnItemSelected += args =>
        {
            button.SelectId(args.Id);
            picked((T) (object) (byte) args.Id);
        };
        return button;
    }

    /// <summary>Enables a control with its tooltip, or disables it with the reason why under the tooltip.</summary>
    private static void Allow(BaseButton button, string tooltip, string? reason)
    {
        button.Disabled = reason != null;
        button.ToolTip = reason == null ? tooltip : $"{tooltip}\n{reason}";
    }

    #endregion

    #region Closing

    /// <summary>A new marking nothing was drawn in yet, which isn't worth saving or asking about.</summary>
    private static bool IsEmpty(StudioMarking marking)
    {
        return marking.Entry == null && marking.Worn == null && (marking.Art == null || marking.Art.IsBlank() && !marking.Art.HasErase());
    }

    /// <summary>Whether something is open that the library doesn't have as it is, or the character wears something taken off here.</summary>
    private bool HasUnsavedChanges
    {
        get
        {
            if (_doc.BodyUnsaved || _doc.Markings.Any(m => m.Unsaved && !IsEmpty(m)))
                return true;

            if (_released || _character == null)
                return false;

            if (!WGOrganPick.Same(_doc.Organs, _character.InnateOrgans))
                return true;

            // A worn body that isn't here, or can't be, stays on.
            return _character.CustomMarkings.Any(worn => _opened.Contains(worn) && _doc.Markings.All(m => m.Worn != worn))
                   || BodiesEnabled && _character.BodyRig is { } body && body != _unread && _loading is not { Step: false }
                   && _doc.Body == null && _doc.CanUndo;
        }
    }

    /// <summary>Opens another body in place of this one, once the player gives up what isn't saved of it.</summary>
    private void Replace(Action open)
    {
        EndStroke();
        _replacePrompt?.Close();
        if (!_doc.BodyWorkedOn)
        {
            open();
            return;
        }

        var prompt = new StudioReplaceWindow(_doc.BodyName);
        prompt.OnReplace += open;
        _replacePrompt = prompt;
        prompt.OpenCentered();
    }

    /// <summary>Asks before closing over unsaved edits: save, discard, or keep editing.</summary>
    public override void Close()
    {
        EndStroke();
        if (_closeConfirmed || !HasUnsavedChanges)
        {
            base.Close();
            return;
        }

        if (_closePrompt is { IsOpen: true })
        {
            _closePrompt.MoveToFront();
            return;
        }

        var prompt = new CustomMarkingCloseWindow();
        prompt.OnSave += () =>
        {
            prompt.Close();
            Save(true, true);
        };
        prompt.OnDiscard += () =>
        {
            prompt.Close();
            _closeConfirmed = true;
            Close();
        };
        _closePrompt = prompt;
        prompt.OpenCentered();
    }

    #endregion

    #region Shortcuts

    /// <summary>
    /// Keyboard shortcuts, taken while this is the window in front, the cursor isn't over something else and no
    /// text box or popup has the keyboard.
    /// </summary>
    private void OnKey(KeyEventArgs key, KeyEventType type)
    {
        if (type == KeyEventType.Up || !TakesShortcuts())
            return;

        switch (key.Key)
        {
            case Keyboard.Key.Z when key.Control:
                if (key.Shift)
                    Redo();
                else
                    Undo();
                break;
            case Keyboard.Key.Y when key.Control:
                Redo();
                break;
            case Keyboard.Key.LBracket when !key.Control && Art.Frames > 1:
                SetFrame(_frame - 1);
                break;
            case Keyboard.Key.RBracket when !key.Control && Art.Frames > 1:
                SetFrame(_frame + 1);
                break;
            case Keyboard.Key.LBracket when !key.Control && HasFrames:
                StepPose(-1);
                break;
            case Keyboard.Key.RBracket when !key.Control && HasFrames:
                StepPose(1);
                break;
            case Keyboard.Key.Left when Arrow(-1, 0):
            case Keyboard.Key.Right when Arrow(1, 0):
            case Keyboard.Key.Up when Arrow(0, -1):
            case Keyboard.Key.Down when Arrow(0, 1):
                break;
            default:
                if (type == KeyEventType.Repeat || key.Control || key.Alt || !Shortcut(key.Key, key.Shift))
                    return;
                break;
        }

        key.Handle();
    }

    /// <summary>Runs the single key shortcut for a key, if it has one.</summary>
    private bool Shortcut(Keyboard.Key key, bool shift)
    {
        switch (key)
        {
            case Keyboard.Key.B:
                SetTool(Tool.Pencil);
                return true;
            case Keyboard.Key.E:
                SetTool(Tool.Eraser);
                return true;
            case Keyboard.Key.F:
                SetTool(Tool.Fill);
                return true;
            case Keyboard.Key.I:
                SetTool(Tool.Picker);
                return true;
            case Keyboard.Key.M:
                SetMirror(!_sketch.Mirror);
                return true;
            case Keyboard.Key.S:
                SetSideMirror(!_sketch.SideMirror);
                return true;
            case Keyboard.Key.Minus:
            case Keyboard.Key.NumpadSubtract:
                SetBrush(_sketch.Brush - 1);
                return true;
            case Keyboard.Key.Equal:
            case Keyboard.Key.NumpadAdd:
                SetBrush(_sketch.Brush + 1);
                return true;
            case >= Keyboard.Key.Num1 and <= Keyboard.Key.Num5 when shift:
                SetRoom((StudioRoom) (key - Keyboard.Key.Num1));
                return true;
            case Keyboard.Key.Num6 when shift:
                SetRoom(StudioRoom.Build, StudioTab.Abilities);
                return true;
            case Keyboard.Key.Num1:
                SetLayer(ArtLayer.Drawing);
                return true;
            case Keyboard.Key.Num2:
                SetLayer(ArtLayer.Erase);
                return true;
            case Keyboard.Key.Num3:
                SetLayer(ArtLayer.Glow);
                return true;
            case Keyboard.Key.T when _doc.Body != null || _movementOpen:
                ShowMovement(!_movementOpen);
                return true;
            case Keyboard.Key.Space when shift && _movementPanel.VisibleInTree:
                _movementPlay.Pressed = _choices.Plays = !_choices.Plays;
                return true;
            case Keyboard.Key.Space when Art.Frames > 1:
                SetPlaying(!_playing);
                return true;
            case Keyboard.Key.Space when HasFrames && MotionFrames != null:
                SetPlayingMotion(!_playingMotion);
                return true;
            default:
                return false;
        }
    }

    private bool TakesShortcuts()
    {
        if (!IsOpen || Parent is not { } parent || parent.GetChild(parent.ChildCount - 1) != this)
            return false;

        if (UserInterfaceManager.KeyboardFocused is LineEdit or TextEdit)
            return false;

        // Keys pressed over the game or another window are theirs: in a round these are movement and hotbar keys.
        if (UserInterfaceManager.CurrentlyHovered is { } hovered && !IsAncestorOf(hovered))
            return false;

        return UserInterfaceManager.ModalRoot.Children.All(popup => !popup.Visible);
    }

    private bool IsAncestorOf(Control control)
    {
        for (var at = control; at != null; at = at.Parent)
        {
            if (at == this)
                return true;
        }

        return false;
    }

    #endregion
}
