using System.Linq;
using System.Numerics;
using Content.Client._WG.PowderToy.Engine;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PowderToy;

/// <summary>The View, Physics and Speed menus.</summary>
public sealed partial class PowderToyWindow
{
    private const float FullSpeed = 60;
    private const float NearFullSpeed = 55;
    private const float TickBudget = 1000 / FullSpeed;
    private const float SpeedWidth = 330;

    // A view's button and the gap beside it, and the menu's own edges.
    private const float ViewWidth = PowderToySession.ThumbnailWidth + 14;
    private const float ViewMenuMargin = 20;

    // The original starts with open edges, where everything falls out of the picture.
    private const int UsualEdge = PowderConfig.EdgeSolid;

    private static readonly string[] Gravities = { "vertical", "off", "radial" };
    private static readonly string[] Edges = { "void", "solid", "loop" };

    private readonly Popup _viewMenu = new();
    private readonly Popup _physicsMenu = new();
    private readonly Popup _speedMenu = new();
    private readonly Dictionary<Popup, uint> _hiddenFrames = new();
    private readonly List<float> _ticks = new();
    private readonly List<float> _draws = new();
    private readonly List<BaseButton> _viewButtons = new();
    private readonly List<BaseButton> _gravityButtons = new();
    private readonly List<BaseButton> _edgeButtons = new();
    private PowderToyTimes? _times;
    private PowderView _view = PowderView.Fire;
    private float _untilSpeed;
    private int _gravity;
    private int _edge = UsualEdge;

    private Label _viewWord = default!;
    private GridContainer _viewGrid = default!;
    private PowderToyButton _viewButton = default!;
    private PowderToyButton _speedButton = default!;
    private Label _physicsChanged = default!;
    private CheckBox _heat = default!;
    private CheckBox _newtonian = default!;
    private CheckBox _level = default!;
    private PowderToyButton _resetPhysics = default!;
    private PowderToyMeter _speedBar = default!;
    private (PowderToyMeter Meter, Label Value) _speedMeter;
    private (PowderToyMeter Meter, Label Value) _tickMeter;
    private (PowderToyMeter Meter, Label Value) _drawMeter;
    private Label _particles = default!;
    private RichTextLabel _speedText = default!;

    private void AddMenus(BoxContainer toolbar)
    {
        var accent = _style.Skin.Accent;
        _viewButton = new PowderToyButton("eye", ViewName(_view), accent) { ToolTip = Loc.GetString("wg-powder-toy-view-tip") };
        _viewWord = _style.Muted(Loc.GetString("wg-powder-toy-view"));
        _viewButton.Row.AddChild(_viewWord);
        _viewWord.SetPositionInParent(1);
        Attach(_viewButton, _viewMenu, BuildViews(), false);
        _viewMenu.OnPopupOpen += () => SetThumbnails(true);
        _viewMenu.OnPopupHide += () => SetThumbnails(false);

        var physics = new PowderToyButton("sliders", Loc.GetString("wg-powder-toy-physics"), accent)
        {
            ToolTip = Loc.GetString("wg-powder-toy-physics-tip"),
        };
        _physicsChanged = new Label { FontColorOverride = accent, Visible = false };
        physics.Row.AddChild(_physicsChanged);
        _physicsChanged.SetPositionInParent(2);
        Attach(physics, _physicsMenu, BuildPhysics(), false);

        _speedButton = new PowderToyButton(null, string.Empty)
        {
            ToolTip = Loc.GetString("wg-powder-toy-speed-tip"),
            HorizontalExpand = true,
            HorizontalAlignment = HAlignment.Right,
        };
        _speedBar = new PowderToyMeter(_style) { SetWidth = 44 };
        _speedButton.Row.AddChild(_speedBar);
        _speedBar.SetPositionFirst();
        Attach(_speedButton, _speedMenu, BuildSpeed(), true);

        toolbar.AddChild(_viewButton);
        toolbar.AddChild(physics);
        toolbar.AddChild(Divider());
        toolbar.AddChild(_share);
        toolbar.AddChild(_browse);
        toolbar.AddChild(_speedButton);
    }

    /// <summary>Makes a button open and close a menu under it.</summary>
    private void Attach(PowderToyButton button, Popup menu, Control contents, bool fromRight)
    {
        menu.AddChild(new PanelContainer
        {
            PanelOverride = _style.Panel(_style.Skin.GlassRaised, _style.Skin.EdgeLight, 12),
            MouseFilter = MouseFilterMode.Stop,
            Children = { contents },
        });
        menu.OnPopupHide += () =>
        {
            _hiddenFrames[menu] = _timing.CurFrame;
            button.Pressed = false;
            menu.Orphan();
        };

        // A click on the button closes its open menu before the button hears of it, and mustn't open it again.
        var closing = false;
        button.ToggleMode = true;
        button.OnButtonDown += _ => closing = _hiddenFrames.TryGetValue(menu, out var frame) && frame == _timing.CurFrame;
        button.OnToggled += args =>
        {
            if (closing || !args.Pressed || button.Root == null)
            {
                button.Pressed = false;
                menu.Close();
                return;
            }

            // As many views across as fit, since a window of its own can be narrower than five.
            if (menu == _viewMenu)
                _viewGrid.Columns = Math.Clamp((int) ((button.Root.Width - ViewMenuMargin) / ViewWidth), 2, 5);

            OpenMenu(button, menu, fromRight);
        };
    }

    private static void OpenMenu(Control button, Popup menu, bool fromRight)
    {
        var left = button.GlobalPosition.X + (fromRight ? button.Width - SpeedWidth : 0);
        button.Root!.ModalRoot.AddChild(menu);
        menu.Open(UIBox2.FromDimensions(new Vector2(left, button.GlobalPosition.Y + button.Height + 4), Vector2.One));
    }

    /// <summary>
    /// Lights one button of a set. A <see cref="ButtonGroup"/> can't do it here, since buttons leave their group when
    /// their menu closes.
    /// </summary>
    public static void PressOnly(IReadOnlyList<BaseButton> buttons, int chosen)
    {
        for (var i = 0; i < buttons.Count; i++)
        {
            buttons[i].Pressed = i == chosen;
        }
    }

    private void CloseMenus()
    {
        _viewMenu.Close();
        _physicsMenu.Close();
        _speedMenu.Close();
    }

    private Control BuildViews()
    {
        _viewGrid = new GridContainer { Columns = 5, HSeparationOverride = 6, VSeparationOverride = 6 };
        foreach (var view in Enum.GetValues<PowderView>())
        {
            // White, so that the style sheet's button colours show through it.
            var box = new StyleBoxFlat { BackgroundColor = Color.White };
            box.SetContentMarginOverride(StyleBox.Margin.All, 4);
            var button = new ContainerButton
            {
                StyleClasses = { ContainerButton.StyleClassButton },
                StyleBoxOverride = box,
                ToggleMode = true,
                Pressed = view == _view,
                Children =
                {
                    new BoxContainer
                    {
                        Orientation = BoxContainer.LayoutOrientation.Vertical,
                        SeparationOverride = 2,
                        Children =
                        {
                            new PowderToyThumbnail(Screen, view),
                            new Label { Text = ViewName(view), Align = Label.AlignMode.Center, FontOverride = _style.Small },
                        },
                    },
                },
            };
            button.OnPressed += _ =>
            {
                SetView(view);
                _viewMenu.Close();
            };
            _viewButtons.Add(button);
            _viewGrid.AddChild(button);
        }

        return _viewGrid;
    }

    private void SetView(PowderView view)
    {
        _view = view;
        _viewButton.Caption.Text = ViewName(view);
        PressOnly(_viewButtons, (int) view);
        if (Screen.Session is not { } session)
            return;

        session.View = view;
        session.Redraw();
    }

    private void SetThumbnails(bool on)
    {
        if (Screen.Session is not { } session)
            return;

        session.Thumbnails = on;
        session.Redraw();
    }

    private static string ViewName(PowderView view) => Loc.GetString($"wg-powder-toy-view-{view.ToString().ToLowerInvariant()}");

    private Control BuildPhysics()
    {
        _heat = new CheckBox { Text = Loc.GetString("wg-powder-toy-ambient-heat") };
        _newtonian = new CheckBox { Text = Loc.GetString("wg-powder-toy-newtonian-gravity") };
        _level = new CheckBox { Text = Loc.GetString("wg-powder-toy-level-water") };
        _resetPhysics = new PowderToyButton("rotate-right", Loc.GetString("wg-powder-toy-reset-physics"))
        {
            HorizontalAlignment = HAlignment.Left,
            Visible = false,
        };
        _resetPhysics.OnPressed += _ =>
        {
            _gravity = 0;
            _edge = UsualEdge;
            _heat.Pressed = _newtonian.Pressed = _level.Pressed = false;
            ApplyPhysics();
        };

        var menu = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            SetWidth = 410,
            Children =
            {
                Choice("gravity", Gravities, _gravityButtons, id => _gravity = id),
                Choice("edge", Edges, _edgeButtons, id => _edge = id),
                new PanelContainer { PanelOverride = new StyleBoxFlat(_style.Skin.EdgeSoft), SetHeight = 1 },
            },
        };
        foreach (var (box, key) in new[] { (_heat, "ambient-heat"), (_newtonian, "newtonian-gravity"), (_level, "level-water") })
        {
            box.OnToggled += _ => ApplyPhysics();
            var text = _style.Muted(Loc.GetString($"wg-powder-toy-{key}-desc"), true);
            text.Margin = new Thickness(26, 0, 0, 0);
            menu.AddChild(new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                Children = { box, text },
            });
        }

        menu.AddChild(_resetPhysics);
        return menu;
    }

    private Control Choice(string key, string[] options, List<BaseButton> buttons, Action<int> chosen)
    {
        var name = _style.Muted(Loc.GetString($"wg-powder-toy-{key}"));
        name.MinWidth = 64;
        var row = Row(2);
        row.AddChild(name);
        for (var i = 0; i < options.Length; i++)
        {
            var id = i;
            var button = new Button
            {
                Text = Loc.GetString($"wg-powder-toy-{key}-{options[i]}"),
                ToggleMode = true,
                HorizontalExpand = true,
                SizeFlagsStretchRatio = 1,
            };
            button.OnPressed += _ =>
            {
                chosen(id);
                ApplyPhysics();
            };
            buttons.Add(button);
            row.AddChild(button);
        }

        return row;
    }

    /// <summary>Sends every physics option to the game and shows how many aren't at their usual setting.</summary>
    private void ApplyPhysics()
    {
        PressOnly(_gravityButtons, _gravity);
        PressOnly(_edgeButtons, _edge);
        var changed = new[] { _gravity != 0, _edge != UsualEdge, _heat.Pressed, _newtonian.Pressed, _level.Pressed }.Count(c => c);
        _physicsChanged.Visible = _resetPhysics.Visible = changed > 0;
        _physicsChanged.Text = Loc.GetString("wg-powder-toy-physics-changed", ("count", changed));

        var gravity = _gravity;
        var edge = _edge;
        var heat = _heat.Pressed;
        var newtonian = _newtonian.Pressed;
        var level = _level.Pressed;
        Screen.Session?.Edit(sim =>
        {
            sim.GravityMode = gravity;
            sim.AmbientHeat = heat;
            sim.WaterEqualTest = level;
            if (sim.EdgeMode != edge)
                sim.SetEdgeMode(edge);
            if (sim.NewtonianGravity != newtonian)
                sim.SetNewtonianGravity(newtonian);
        });
    }

    private Control BuildSpeed()
    {
        _particles = _style.Number();
        _speedText = new RichTextLabel();
        var menu = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            // The panel around it has a margin of 12 on each side.
            SetWidth = SpeedWidth - 24,
        };
        _speedMeter = AddMeter(menu, "speed");
        _tickMeter = AddMeter(menu, "simulate");
        _drawMeter = AddMeter(menu, "draw");
        menu.AddChild(Pair(Loc.GetString("wg-powder-toy-particles"), _particles));
        menu.AddChild(new PanelContainer { PanelOverride = new StyleBoxFlat(_style.Skin.EdgeSoft), SetHeight = 1 });
        menu.AddChild(_speedText);
        return menu;
    }

    private (PowderToyMeter, Label) AddMeter(BoxContainer menu, string key)
    {
        var value = _style.Number();
        var meter = new PowderToyMeter(_style);
        menu.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children = { Pair(Loc.GetString($"wg-powder-toy-{key}"), value), meter },
        });
        return (meter, value);
    }

    private BoxContainer Pair(string name, Label value)
    {
        var row = Row(8);
        var label = _style.Muted(name);
        label.HorizontalExpand = true;
        row.AddChild(label);
        row.AddChild(value);
        return row;
    }

    /// <summary>Twice a second, shows how fast the game has been running.</summary>
    private void UpdateSpeed(float deltaSeconds)
    {
        _untilSpeed -= deltaSeconds;
        if (_untilSpeed > 0 || Screen.Session is not { } session || _times == null)
            return;

        // The time since the last look, which is a little over half a second.
        var seconds = 0.5f - _untilSpeed;
        _untilSpeed = 0.5f;
        _ticks.Clear();
        _draws.Clear();
        session.TakeTimes(_times, _ticks, _draws);

        var speed = Math.Min(FullSpeed, _ticks.Count / seconds);
        var full = speed >= NearFullSpeed;
        var colour = full ? _style.Skin.Good : _style.Skin.Caution;
        var shown = MathF.Round(full ? FullSpeed : speed).ToString("0");
        _speedBar.Ratio = speed / FullSpeed;
        _speedBar.Colour = colour;
        _speedButton.Caption.Text = Loc.GetString("wg-powder-toy-ticks", ("ticks", shown));

        _speedMeter.Meter.Ratio = speed / FullSpeed;
        _speedMeter.Meter.Colour = colour;
        _speedMeter.Value.Text = Loc.GetString("wg-powder-toy-ticks-of", ("ticks", shown));
        ShowTime(_tickMeter, _ticks);
        ShowTime(_drawMeter, _draws);
        _particles.Text = session.ParticleCount.ToString("N0");
        var state = Screen.HasFailed ? "failed" : _paused ? "paused" : full ? "full" : "slow";
        _speedText.SetMessage(Loc.GetString($"wg-powder-toy-speed-{state}"), defaultColor: _style.Skin.TextMuted);
    }

    private void ShowTime((PowderToyMeter Meter, Label Value) row, List<float> times)
    {
        var time = times.DefaultIfEmpty().Average();
        row.Meter.Ratio = time / TickBudget;
        row.Meter.Colour = time <= TickBudget ? _style.Skin.Good : _style.Skin.Caution;
        row.Value.Text = Loc.GetString("wg-powder-toy-milliseconds", ("time", time.ToString("0.0")));
    }
}
