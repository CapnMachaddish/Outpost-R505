using System.Linq;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The rooms: the rail on the left picks one, and the panel on the right holds the tools of the one picked. What the cursor
// does on the canvas goes by the room, its tab and what is picked.
public sealed partial class CharacterStudioWindow
{
    private const float RailWidth = 72;

    /// <summary>The icon of each room, and which of the skin's hues it has.</summary>
    private static readonly Dictionary<StudioRoom, (string Icon, int Hue)> RoomLooks = new()
    {
        [StudioRoom.Paint] = ("paintbrush", 0),
        [StudioRoom.Build] = ("person", 1),
        [StudioRoom.Dress] = ("shirt", 2),
        [StudioRoom.Animate] = ("person-running", 4),
        [StudioRoom.Check] = ("check", 3),
    };

    private static readonly Dictionary<StudioRoom, StudioTab[]> RoomTabs = new()
    {
        [StudioRoom.Build] = new[] { StudioTab.Shape, StudioTab.Abilities },
        [StudioRoom.Dress] = new[] { StudioTab.Items, StudioTab.Clothes },
    };

    private readonly Dictionary<StudioRoom, Button> _roomButtons = new();
    private readonly Dictionary<StudioRoom, Control> _roomPanels = new();
    private readonly Dictionary<StudioTab, Button> _tabButtons = new();
    private readonly List<StudioFold> _folds = new();

    /// <summary>The tab last open in each room that has some.</summary>
    private readonly Dictionary<StudioRoom, StudioTab> _tabs = RoomTabs.ToDictionary(room => room.Key, room => room.Value[0]);

    private StudioRoom _room = StudioRoom.Build;

    /// <summary>The panel on the right, whose place the body moving over a floor takes on a small screen.</summary>
    private Control _inspector = default!;

    private StudioText _panelTitle = default!;
    private Label _taskBadge = default!;

    /// <summary>What a species' own body lacks for the room, and the way to one that has it.</summary>
    private Control _speciesPanel = default!;

    private RichTextLabel _speciesNote = default!;
    private Button _customButton = default!;

    private Control _frameRow = default!;
    private StudioText _frameName = default!;
    private Button _frameStanding = default!;
    private CustomMarkingIconButton _framePlay = default!;

    /// <summary>Whether joints and clothes are drawn on the canvas: in the room that starts with them, and in all the others.</summary>
    private (bool Build, bool Others) _bonesIn = (true, false);

    private (bool Check, bool Others) _clothesIn = (true, false);

    /// <summary>Whether the canvas moves the spot where a human stands, which is a mode of the whole body in Build.</summary>
    private bool _placingFrame;

    /// <summary>What the dolls were dressed for: whether at all, and for the clothes that limbs wear.</summary>
    private (bool Dressed, bool Clothing) _dollsWear;

    public StudioRoom Room => _room;

    /// <summary>The tab open in the room, or none in a room without any.</summary>
    public StudioTab Tab => _tabs.GetValueOrDefault(_room);

    /// <summary>Whether the dolls wear their outfit.</summary>
    private bool Dressed => _room is StudioRoom.Dress or StudioRoom.Check || _dressed.Pressed;

    /// <summary>Whether the room works on the frame picked, rather than on how the body stands.</summary>
    private bool KeepsFrame => _room is StudioRoom.Paint or StudioRoom.Animate || _room == StudioRoom.Dress && Tab == StudioTab.Items;

    /// <summary>Whether the frames of the body can be picked and played here.</summary>
    private bool HasFrames => KeepsFrame && _doc.Body != null && PickedMarking == null
                              && (MaxPoseFrames > 0 || _doc.Body.Animations.Count > 0);

    private Control BuildRail()
    {
        var group = new ButtonGroup();
        var rail = Column();
        rail.SetWidth = RailWidth;
        foreach (var room in Enum.GetValues<StudioRoom>())
        {
            var (icon, hue) = RoomLooks[room];
            var glyph = WGFontAwesome.Label(icon, 16);
            glyph.HorizontalAlignment = HAlignment.Center;
            glyph.AddStyleClass(StyleWolfgate.StyleClassHue(hue));
            var name = new Label { Text = StudioTools.RoomName(room), HorizontalAlignment = HAlignment.Center };
            var button = new Button
            {
                Name = $"Room{room}",
                ToggleMode = true,
                Group = group,
                MinHeight = 58,
                ToolTip = Loc.GetString($"wg-studio-room-{room.ToString().ToLowerInvariant()}-tooltip", ("key", (int) room + 1)),
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
                Children =
                {
                    new BoxContainer
                    {
                        Orientation = BoxContainer.LayoutOrientation.Vertical,
                        SeparationOverride = 2,
                        VerticalAlignment = VAlignment.Center,
                        // Names may use the button's own margins.
                        Margin = new Thickness(-9, 0),
                        Children = { glyph, name },
                    },
                },
            };
            button.OnPressed += _ => SetRoom(room);
            if (room == StudioRoom.Check)
            {
                _taskBadge = new Label
                {
                    HorizontalAlignment = HAlignment.Right,
                    VerticalAlignment = VAlignment.Top,
                    StyleClasses = { StyleWolfgate.StyleClassCreatorCardTitle },
                };
                button.AddChild(_taskBadge);
            }

            _roomButtons[room] = button;
            rail.AddChild(button);
        }

        return rail;
    }

    private Control BuildRight()
    {
        _panelTitle = new StudioText(true) { HorizontalExpand = true, StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } };
        _customButton = ToolRow("make-custom", TextButton("wg-studio-tool-make-custom", MakeCustom));
        _speciesNote = new RichTextLabel { HorizontalExpand = true };
        _speciesPanel = Column(_speciesNote, _customButton);

        var column = Column(BuildTabs(), _panelTitle, BuildFrameRow(), _speciesPanel);
        foreach (var (room, panel) in new (StudioRoom, Control)[]
                 {
                     (StudioRoom.Paint, BuildPaintRoom()),
                     (StudioRoom.Build, BuildBuildRoom()),
                     (StudioRoom.Dress, BuildDressRoom()),
                     (StudioRoom.Animate, BuildAnimateRoom()),
                     (StudioRoom.Check, BuildCheckRoom()),
                 })
        {
            panel.HorizontalExpand = true;
            panel.Margin = new Thickness(0, 0, 8, 0);
            _roomPanels[room] = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { panel } };
            column.AddChild(_roomPanels[room]);
        }

        _inspector = Card(column);
        _inspector.VerticalExpand = true;
        var right = Column(_inspector);
        if (!_movementBeside)
            right.AddChild(_movementPanel);

        right.SetWidth = RightWidth;
        return right;
    }

    /// <summary>The tabs of every room that has some, of which those of the room open are shown.</summary>
    private Control BuildTabs()
    {
        var row = Row();
        row.SeparationOverride = 2;
        foreach (var (room, tabs) in RoomTabs)
        {
            var group = new ButtonGroup();
            foreach (var tab in tabs)
            {
                var button = new Button
                {
                    Name = $"Tab{tab}",
                    Text = StudioTools.TabName(tab),
                    ToolTip = Loc.GetString($"wg-studio-tab-{tab.ToString().ToLowerInvariant()}-tooltip"),
                    ToggleMode = true,
                    Group = group,
                    HorizontalExpand = true,
                    StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
                };
                button.OnPressed += _ => SetRoom(room, tab);
                _tabButtons[tab] = button;
                row.AddChild(button);
            }
        }

        return row;
    }

    /// <summary>Which frame is worked on, in the rooms besides Animate that change one.</summary>
    private Control BuildFrameRow()
    {
        _frameName = new StudioText(true) { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        _framePlay = new CustomMarkingIconButton("play", Loc.GetString("wg-character-studio-motion-play"), IconScale) { ToggleMode = true };
        _framePlay.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        _framePlay.OnToggled += args =>
        {
            if (PickedMarking != null)
                SetPlaying(args.Pressed);
            else
                SetPlayingMotion(args.Pressed);
        };
        _frameStanding = TextButton("wg-character-studio-motion-standing", LeaveFrame);
        _frameStanding.ToolTip = Loc.GetString("wg-character-studio-motion-standing-tooltip");
        return _frameRow = Row(
            _frameName,
            Command("left", "wg-studio-frame-before", () => StepFrame(-1)),
            Command("right", "wg-studio-frame-after", () => StepFrame(1)),
            _framePlay,
            _frameStanding);
    }

    /// <summary>Goes a frame on or back in the marking picked, or in the body's animation.</summary>
    private void StepFrame(int by)
    {
        if (PickedMarking != null)
            SetFrame(_frame + by);
        else
            StepPose(by);
    }

    private void FillFrameRow()
    {
        var frames = MotionFrames?.Count ?? 0;
        var animated = _room == StudioRoom.Paint && PickedMarking != null && Art.Frames > 1;
        _frameRow.Visible = animated || _room != StudioRoom.Animate && HasFrames && frames > 0;
        if (!_frameRow.Visible)
            return;

        _framePlay.Pressed = animated ? _playing : _playingMotion;
        _frameStanding.Visible = !animated && PoseFrame != null;
        _frameName.Text = animated ? Loc.GetString("wg-studio-frame-marking", ("frame", _frame + 1), ("frames", Art.Frames))
            : PoseFrame == null ? Loc.GetString("wg-studio-frame-standing", ("animation", MotionName))
            : Loc.GetString("wg-studio-frame-body", ("animation", MotionName), ("frame", _pose + 1), ("frames", frames));
    }

    /// <summary>Opens a room, and one of its tabs or the one that was open there last.</summary>
    public void SetRoom(StudioRoom room, StudioTab tab = StudioTab.None)
    {
        EndStroke();
        StopPlaying();
        EnterRoom(room, tab);
        // Items are on the body, and in the frame picked; a marking's art is over the standing body.
        if (_room == StudioRoom.Dress && Tab == StudioTab.Items && _doc.Body != null && PickedMarking != null)
            _pick = StudioPick.Body;

        CheckPick();
        LoadSketch();
        Changed(false);
        FollowGarment();
    }

    /// <summary>Goes to a room, for whoever brings the window up to date afterwards.</summary>
    private void EnterRoom(StudioRoom room, StudioTab tab = StudioTab.None)
    {
        _room = room;
        _placingFrame = false;
        if (tab != StudioTab.None)
            _tabs[room] = tab;

        // There it takes the place of the panel, which other rooms need.
        if (!_movementBeside && room != StudioRoom.Animate)
            ShowMovement(false);

        _showBones.Pressed = room == StudioRoom.Build ? _bonesIn.Build : _bonesIn.Others;
        _dressed.Pressed = room == StudioRoom.Check ? _clothesIn.Check : _clothesIn.Others;
    }

    /// <summary>Opens the room that has a use of the canvas, unless there is nothing there to use it on.</summary>
    public void SetMode(StudioMode mode)
    {
        if (ModeReason(mode) != null)
            return;

        switch (mode)
        {
            case StudioMode.Draw:
                SetRoom(StudioRoom.Paint);
                break;
            case StudioMode.Arrange when PoseFrame != null:
                SetRoom(StudioRoom.Animate);
                break;
            case StudioMode.Arrange:
                SetRoom(StudioRoom.Build, StudioTab.Shape);
                break;
            case StudioMode.Clothing:
                SetRoom(StudioRoom.Dress, StudioTab.Clothes);
                break;
            case StudioMode.Anchors:
                SetRoom(StudioRoom.Dress, StudioTab.Items);
                break;
            case StudioMode.Frame:
                Pick(StudioPick.Body);
                SetRoom(StudioRoom.Build, StudioTab.Shape);
                PlaceFrame(true);
                break;
            case StudioMode.Organs:
                SetRoom(StudioRoom.Build, StudioTab.Abilities);
                break;
            case StudioMode.Look:
                SetRoom(StudioRoom.Check);
                break;
        }
    }

    /// <summary>What the canvas is used for in the room, if there is something there to use it on.</summary>
    private StudioMode RoomMode => _room switch
    {
        StudioRoom.Paint => StudioMode.Draw,
        StudioRoom.Build when Tab == StudioTab.Abilities => StudioMode.Organs,
        StudioRoom.Build when _placingFrame && _pick.Kind == StudioPickKind.Body => StudioMode.Frame,
        StudioRoom.Build => StudioMode.Arrange,
        StudioRoom.Dress when Tab == StudioTab.Clothes => StudioMode.Clothing,
        StudioRoom.Dress => StudioMode.Anchors,
        // How the body stands is changed in Build, so that nobody moves it for all frames by accident here.
        StudioRoom.Animate when PoseFrame != null || PickedMarking != null => StudioMode.Arrange,
        _ => StudioMode.Look,
    };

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
            _ => null,
        };
    }

    /// <summary>Has the canvas do what the room is for, or only show the character while there is nothing to do it to.</summary>
    private void CheckMode()
    {
        _placingFrame &= _pick.Kind == StudioPickKind.Body && _doc.Body is { Canvas: > BodyRigRules.FrameSize };
        var mode = RoomMode;
        _mode = ModeReason(mode) == null ? mode : StudioMode.Look;
    }

    /// <summary>Goes where frames are worked on, if the room isn't about them.</summary>
    private void KeepFrame()
    {
        if (!KeepsFrame)
            SetRoom(StudioRoom.Animate);
    }

    /// <summary>The room for a layer that was picked in one that has nothing for it.</summary>
    private StudioRoom RoomFor(StudioPick pick)
    {
        return pick.Kind switch
        {
            StudioPickKind.Marking when _room is StudioRoom.Dress or StudioRoom.Check => StudioRoom.Paint,
            StudioPickKind.Part when _room == StudioRoom.Check => StudioRoom.Build,
            _ => _room,
        };
    }

    /// <summary>Shows the panel of the room open, and in it what goes with the layer picked.</summary>
    private void FillRoom()
    {
        foreach (var (room, button) in _roomButtons)
        {
            if (room == _room)
                button.Pressed = true;

            _roomPanels[room].Visible = room == _room;
        }

        var tabs = RoomTabs.GetValueOrDefault(_room);
        foreach (var (tab, button) in _tabButtons)
        {
            button.Visible = tabs != null && Array.IndexOf(tabs, tab) >= 0;
            if (button.Visible && tab == Tab)
                button.Pressed = true;
        }

        var needs = _doc.Body == null && BodiesEnabled
            ? _room switch
            {
                StudioRoom.Build when Tab == StudioTab.Shape && PickedMarking == null => "wg-character-studio-species-note",
                StudioRoom.Dress when Tab == StudioTab.Items => "wg-studio-species-items",
                StudioRoom.Dress => "wg-studio-species-clothes",
                StudioRoom.Animate when PickedMarking == null => "wg-studio-species-animate",
                _ => null,
            }
            : null;
        _speciesPanel.Visible = needs != null;
        if (needs != null)
            _speciesNote.SetMessage(Loc.GetString(needs));

        // One set of boxes says what moves along, in the two rooms that move art.
        PutArrange(_room == StudioRoom.Animate ? _animateArrange : _buildArrange);
        _arrangePanel.Visible = _mode == StudioMode.Arrange;
        _withAttached.Visible = PickedPart != null;
    }

    /// <summary>Says what the panel is about, once what it shows is filled in.</summary>
    private void FinishPanel()
    {
        _panelTitle.Text = PanelTitle();
        _panelTitle.Visible = _panelTitle.Text.Length > 0;
        FillFrameRow();
        RefreshFolds();
    }

    private void PutArrange(Control place)
    {
        if (_arrangePanel.Parent == place)
            return;

        _arrangePanel.Orphan();
        place.AddChild(_arrangePanel);
    }

    /// <summary>What the panel is about: the layer picked, the item placed or the animation worked on.</summary>
    private string PanelTitle()
    {
        return _room switch
        {
            StudioRoom.Check => string.Empty,
            StudioRoom.Dress when Tab == StudioTab.Items => _doc.Body != null ? AnchorTitle() : string.Empty,
            StudioRoom.Animate when PickedMarking == null => _doc.Body != null ? MotionName : string.Empty,
            _ when PickedMarking is { } marking => MarkingName(marking),
            _ when PickedPart != null => PartName(_pick.Id),
            _ => Loc.GetString("wg-studio-whole-body"),
        };
    }

    #region Folds

    /// <summary>Makes a fold for a panel's fine settings, open if the player left it so.</summary>
    private StudioFold MakeFold(string id)
    {
        var fold = new StudioFold(id) { Open = OpenFolds().Contains(id) };
        fold.Toggled += _ => RememberFold(fold);
        _folds.Add(fold);
        return fold;
    }

    private List<string> OpenFolds()
    {
        return _cfg.GetCVar(CharacterStudioCVars.OpenFolds).Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private void RememberFold(StudioFold fold)
    {
        var open = OpenFolds();
        open.Remove(fold.Id);
        if (fold.Open)
            open.Add(fold.Id);

        _cfg.SetCVar(CharacterStudioCVars.OpenFolds, string.Join(",", open));
        _cfg.SaveToFile();
    }

    private void RefreshFolds()
    {
        var title = PanelTitle();
        foreach (var fold in _folds)
        {
            fold.Refresh(fold == _garmentFold ? Loc.GetString("wg-studio-tool-garments")
                : fold == _purposeFold ? Loc.GetString("wg-studio-on-purpose-count", ("count", _onPurpose.ChildCount))
                : title.Length == 0 || fold.Holds(_organSearch) && PickedPart == null ? Loc.GetString("wg-studio-more")
                : Loc.GetString("wg-studio-more-for", ("name", title)));
        }
    }

    #endregion
}