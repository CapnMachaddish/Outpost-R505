using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;

namespace Content.Client._WG.CharacterStudio.UI;

// The body moving over a floor, to see whether its walk and its run fit how fast it goes. On a screen with room for it that is
// a column of its own; on a smaller one it takes the panel's place, with the stride to set under it.
public sealed partial class CharacterStudioWindow
{
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;

    private const float MovementWidth = 380;

    /// <summary>What the column adds to the window, with the gap before it.</summary>
    private static readonly Vector2 MovementRoom = new(MovementWidth + 6, 0);

    /// <summary>The speeds time can go at, with the names of their strings.</summary>
    private static readonly (float Rate, string Name)[] Rates = { (1, "full"), (0.5f, "half"), (0.25f, "quarter") };

    private StudioMovement _choices = default!;
    private StudioMovementView _movement = default!;
    private Control _movementPanel = default!;
    private Button _movementButton = default!;
    private OptionButton _movementStance = default!;
    private OptionButton _movementFloor = default!;
    private FloatSpinBox _movementSpeed = default!;
    private Button _movementWalk = default!;
    private Button _movementRun = default!;
    private CustomMarkingIconButton _movementPlay = default!;
    private FloatSpinBox _movementStride = default!;
    private Control _movementStrideRow = default!;
    private Button _movementSuggest = default!;
    private Label _movementGait = default!;
    private RichTextLabel _movementSays = default!;

    /// <summary>The doll that moves, while the view is open.</summary>
    private EntityUid? _mover;

    private bool _movementBeside;

    /// <summary>Whether the view is open.</summary>
    private bool _movementOpen;

    private void InitializeMovement(Vector2 screen)
    {
        _choices = UserInterfaceManager.GetUIController<CharacterStudioUIController>().Movement;
        _movementBeside = screen.X >= WantedSize.X + MovementRoom.X;
        _movement = new StudioMovementView(_choices, _entMan, _cache, _tileDefs) { ToolTip = Loc.GetString("wg-character-studio-movement-view-tooltip") };
        _movement.WalkChanged += SayMovement;
        _movementButton = new Button
        {
            ToolTip = Loc.GetString("wg-character-studio-movement-tooltip"),
            ToggleMode = true,
            HorizontalExpand = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            Children =
            {
                new BoxContainer
                {
                    HorizontalAlignment = HAlignment.Center,
                    SeparationOverride = 6,
                    Children = { WGFontAwesome.Label("person-running"), new Label { Text = Loc.GetString("wg-character-studio-movement") } },
                },
            },
        };
        _movementButton.OnToggled += args => ShowMovement(args.Pressed);
        ToolRow("try", _movementButton);

        var controls = BuildMovementControls();
        _movementGait = Heading("wg-character-studio-movement");
        _movementSays = new RichTextLabel { HorizontalExpand = true, MinHeight = 40, VerticalAlignment = VAlignment.Top };
        _movement.VerticalExpand = true;
        _movement.HorizontalExpand = true;
        var close = WGFontAwesome.Label("xmark");
        var closes = new Button { ToolTip = Loc.GetString("wg-character-studio-movement-close"), Children = { close } };
        closes.OnPressed += _ => ShowMovement(false);
        _movementGait.HorizontalExpand = true;
        var column = Column(Row(_movementGait, closes), _movement, _movementSays, controls);
        column.SeparationOverride = 2;
        _movementPanel = Card(column);
        _movementPanel.VerticalExpand = true;
        if (_movementBeside)
            _movementPanel.SetWidth = MovementWidth;

        _movementPanel.Visible = false;
    }

    private Control BuildMovementControls()
    {
        _movementPlay = new CustomMarkingIconButton("play", Loc.GetString("wg-character-studio-movement-play"), IconScale)
        {
            ToggleMode = true,
            Pressed = _choices.Plays,
        };
        _movementPlay.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        _movementPlay.OnToggled += args => _choices.Plays = args.Pressed;

        _movementWalk = SpeedButton("wg-character-studio-motion-walk", StudioMovement.WalkSpeed);
        _movementRun = SpeedButton("wg-character-studio-motion-run", StudioMovement.RunSpeed);
        _movementSpeed = new FloatSpinBox(0.5f, 1)
        {
            Name = "MovementSpeed",
            HorizontalExpand = true,
            IsValid = speed => speed is >= StudioMovement.SlowestSpeed and <= StudioMovement.FastestSpeed,
            Value = _choices.Speed,
        };
        _movementSpeed.OnValueChanged += args => SetMovementSpeed(args.Value);
        // The box's own parts are what is pointed at.
        foreach (var control in _movementSpeed.Children)
        {
            control.ToolTip = Loc.GetString("wg-character-studio-movement-speed-tooltip",
                ("min", StudioMovement.SlowestSpeed), ("max", StudioMovement.FastestSpeed));
        }

        var rate = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-movement-rate-tooltip") };
        for (var i = 0; i < Rates.Length; i++)
        {
            rate.AddItem(Loc.GetString($"wg-character-studio-movement-rate-{Rates[i].Name}"), i);
        }

        rate.SelectId(Math.Max(0, Array.FindIndex(Rates, known => known.Rate == _choices.Rate)));
        rate.OnItemSelected += args =>
        {
            rate.SelectId(args.Id);
            _choices.Rate = Rates[args.Id].Rate;
        };

        var path = Options<StudioPath>("wg-character-studio-movement-path", picked =>
        {
            _choices.Path = picked;
            _movement.Restart();
        });
        path.ToolTip = Loc.GetString("wg-character-studio-movement-path-tooltip");
        path.SelectId((byte) _choices.Path);

        _movementStance = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-movement-stance-tooltip") };
        _movementStance.OnItemSelected += args =>
        {
            _choices.Pose = args.Id - 1;
            _movementStance.SelectId(args.Id);
            _movement.Restart();
            SayMovement();
        };

        _movementFloor = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-movement-floor-tooltip") };
        for (var i = 0; i < StudioMovement.Floors.Length; i++)
        {
            var (tile, name) = StudioMovement.Floors[i];
            if (_tileDefs.TryGetDefinition(tile, out _))
                _movementFloor.AddItem(Loc.GetString($"wg-character-studio-movement-floor-{name}"), i);
        }

        _movementFloor.TrySelectId(Array.FindIndex(StudioMovement.Floors, floor => floor.Tile == _choices.Floor));
        _movementFloor.OnItemSelected += args =>
        {
            _movementFloor.SelectId(args.Id);
            _choices.Floor = StudioMovement.Floors[args.Id].Tile;
        };

        var marks = Check("wg-character-studio-movement-marks", "wg-character-studio-movement-marks-tooltip", _choices.Marks, on => _choices.Marks = on);
        BuildMovementStride();
        ShowMovementSpeed();
        ToolRow("try-stance", _movementStance);
        ToolRow("try-marks", marks);
        foreach (var control in new Control[] { path, _movementFloor, _movementStance, _movementWalk, _movementRun, marks })
        {
            control.HorizontalExpand = true;
        }

        // Few rows, as the floor is shown over them on a small screen.
        var controls = Column(
            Row(_movementPlay, Wide(ToolRow("try-rate", rate)), marks),
            ToolRow("try-speed", Row(_movementWalk, _movementRun, _movementSpeed)),
            Row(ToolRow("try-path", path), ToolRow("try-floor", _movementFloor), _movementStance),
            _movementStrideRow);
        controls.SeparationOverride = 2;
        return controls;
    }

    /// <summary>Makes what sets the stride of the walk shown, which the panel may be hidden for.</summary>
    private void BuildMovementStride()
    {
        _movementStride = new FloatSpinBox(1, 0)
        {
            Name = "MovementStride",
            HorizontalExpand = true,
            IsValid = pixels => pixels is >= 0 and <= BodyRigRules.MaxStride,
        };
        _movementStride.OnValueChanged += args => SetMovementStride((int) MathF.Round(args.Value));
        foreach (var control in _movementStride.Children)
        {
            control.ToolTip = Loc.GetString("wg-character-studio-stride-tooltip", ("max", BodyRigRules.MaxStride));
        }

        _movementSuggest = TextButton("wg-character-studio-stride-suggest", () =>
        {
            if (_movement.Walk is { } walk && _movement.StepsOf(walk)?.Stride is { } stride)
                SetMovementStride(stride);
        });
        _movementSuggest.ToolTip = Loc.GetString("wg-character-studio-stride-suggest-tooltip");
        _movementStrideRow = Row(FieldName("wg-character-studio-stride"), _movementStride, _movementSuggest);
    }

    /// <summary>Sets the stride of the walk that the body goes with in the view.</summary>
    private void SetMovementStride(int stride)
    {
        // The box says so whenever it loses the keyboard, too.
        if (_movement.Walk is { } walk && stride is >= 0 and <= BodyRigRules.MaxStride
            && _doc.Body?.Animation(BodyRigTrigger.Walk, walk) is { } animation && animation.Stride != stride)
        {
            EditBody(body => body.Animation(BodyRigTrigger.Walk, walk)!.Stride = stride);
        }
    }

    private Button SpeedButton(string name, float speed)
    {
        var button = TextButton(name, () => SetMovementSpeed(speed));
        button.ToolTip = Loc.GetString("wg-character-studio-movement-preset-tooltip", ("speed", speed));
        button.ToggleMode = true;
        button.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        return button;
    }

    private void SetMovementSpeed(float speed)
    {
        // The box says so whenever it loses the keyboard, too.
        if (!_movementSpeed.IsValid!(speed))
            return;

        _choices.Speed = speed;
        ShowMovementSpeed();
    }

    private void ShowMovementSpeed()
    {
        _movementWalk.Pressed = _choices.Speed == StudioMovement.WalkSpeed;
        _movementRun.Pressed = _choices.Speed == StudioMovement.RunSpeed;
        if (_movementSpeed.Value != _choices.Speed)
            _movementSpeed.Value = _choices.Speed;
    }

    /// <summary>Opens the body moving over a floor, or closes it.</summary>
    private void ShowMovement(bool show)
    {
        show &= _doc.Body != null;
        _movementButton.Pressed = show;
        if (_movementOpen == show)
            return;

        // It is about the animations, and has the place of the panel on a small screen.
        if (show && _room != StudioRoom.Animate)
            SetRoom(StudioRoom.Animate);

        _movementOpen = show;
        if (_movementBeside)
        {
            Widen(show, MovementRoom);
        }

        _movementPanel.Visible = show;
        _inspector.Visible = _movementBeside || !show;
        if (show)
            MakeMover();
        else
            DeleteMover();
    }

    /// <summary>By how much the window was made wider for the column.</summary>
    private float _widened;

    /// <summary>Makes the window wider for a column beside the inspector, as far as the screen goes, or as wide as before.</summary>
    private void Widen(bool wider, Vector2 room)
    {
        MinSize = wider ? SmallestSize + room : SmallestSize;
        var before = SetSize.X;
        var width = wider ? MathF.Max(before, MathF.Min(before + room.X, Parent?.Width ?? float.MaxValue)) : before - _widened;
        SetSize = Vector2.Max(MinSize, new Vector2(width, SetSize.Y));
        _widened = wider ? SetSize.X - before : 0;
        // It grows to the right, where it may have no room left.
        if (wider && Parent is { } screen)
            LayoutContainer.SetPosition(this, Position with { X = MathF.Max(0, MathF.Min(Position.X, screen.Width - SetSize.X)) });
    }

    /// <summary>Makes the doll that moves, dressed as the others are.</summary>
    private void MakeMover()
    {
        DeleteMover();
        if (!_movementOpen || _character == null || _doc.Body == null)
            return;

        _mover = MakeDoll();
        FollowMover();
    }

    private void DeleteMover()
    {
        var mover = _mover;
        _mover = null;
        _movement.Show(null, null);
        if (mover is { } doll)
            _entMan.DeleteEntity(doll);
    }

    /// <summary>Has the view show the doll in the body it wears now.</summary>
    private void FollowMover()
    {
        if (_mover == null)
            return;

        FillStances();
        _movement.Show(_mover, _localBody);
        SayMovement();
    }

    /// <summary>Lists the poses that a body can move in.</summary>
    private void FillStances()
    {
        _movementStance.Clear();
        _movementStance.AddItem(Loc.GetString("wg-character-studio-motion-standing"), 0);
        var number = 0;
        foreach (var animation in _localBody?.Animations ?? new List<BodyRigAnimation>())
        {
            if (animation.Trigger != BodyRigTrigger.Pose)
                continue;

            number++;
            if (animation.Stays)
                _movementStance.AddItem(Loc.GetString("wg-character-studio-pose-item", ("number", number), ("name", animation.Name)), number);
        }

        if (!_movementStance.TrySelectId(_choices.Pose + 1))
        {
            _choices.Pose = -1;
            _movementStance.SelectId(0);
        }

        // There is nothing to choose from without any.
        _movementStance.Disabled = _movementStance.ItemCount == 1;
    }

    /// <summary>Says which walk the body goes with, and whether its feet keep still in it.</summary>
    private void SayMovement()
    {
        var walk = _movement.Walk;
        var animation = walk is { } number ? _localBody?.Animation(BodyRigTrigger.Walk, number) : null;
        _movementGait.Text = Loc.GetString(animation == null
            ? "wg-character-studio-movement"
            : BodyRigData.GaitOf(walk!.Value) == BodyRigGait.Run
                ? "wg-character-studio-motion-run"
                : "wg-character-studio-motion-walk");
        ShowMovementStride();
        _movementStride.Value = animation?.Stride ?? 0;
        _movementSuggest.Disabled = animation == null || _movement.StepsOf(walk!.Value)?.Stride == null;
        _movementSays.SetMessage(MovementText(animation, animation == null ? null : _movement.StepsOf(walk!.Value)?.Stride));
    }

    /// <summary>Shows the stride of the walk under the view, unless the panel beside it has that one's in sight.</summary>
    private void ShowMovementStride()
    {
        _movementStrideRow.Visible = _movement.Walk is { } walk && _localBody?.Animation(BodyRigTrigger.Walk, walk) != null
                                     && !(_movementBeside && _posePanel.Visible && _motion == (BodyRigTrigger.Walk, walk));
    }

    private static string MovementText(BodyRigAnimation? animation, int? suggested)
    {
        if (animation == null)
            return Loc.GetString("wg-character-studio-movement-none");

        if (animation.Stride == 0)
        {
            return suggested is { } stride
                ? Loc.GetString("wg-character-studio-movement-timed", ("stride", stride))
                : Loc.GetString("wg-character-studio-movement-timed-footless");
        }

        if (suggested is not { } right)
            return Loc.GetString("wg-character-studio-movement-footless");

        var slides = Math.Abs(animation.Stride - right);
        return slides <= 1
            ? Loc.GetString("wg-character-studio-movement-still")
            : Loc.GetString("wg-character-studio-movement-slides", ("pixels", slides), ("stride", right));
    }
}
