using System.Linq;
using System.Numerics;
using Content.Client._WG.PowderToy.Engine;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Stylesheets;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.PowderToy;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.PowderToy;

/// <summary>The game's window: the picture, the menus over it, and everything there is to paint with.</summary>
public sealed partial class PowderToyWindow : DefaultWindow
{
    // The picture is at one and a half times its size in the first and at its own size in the second.
    private static readonly Vector2 PreferredSize = new(1132, 802);
    private static readonly Vector2 SmallestSize = new(690, 610);

    // Narrower than this, buttons lose their words and the brush panel goes.
    private const float RoomyWidth = 940;
    private const float SideWidth = 182;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _cache = default!;

    private readonly PowderToyStyle _style;
    private readonly PowderToyCatalog _catalog = new();
    private readonly PowderToyButton _pause;
    private readonly PowderToyButton _step;
    private readonly WGWarnButton _clear;
    private readonly PowderToyButton _share;
    private readonly PowderToyButton _browse;
    private readonly Label _clearIcon;
    private readonly Control _hints;
    private readonly Control _failed;
    private readonly BoxContainer _side;
    private bool _paused;
    private bool _roomy = true;
    private PowderGalleryWindow? _gallery;
    private PowderShareWindow? _sharing;

    public readonly PowderToyScreen Screen = new();

    public PowderToyWindow()
    {
        IoCManager.InjectDependencies(this);

        _style = new PowderToyStyle(WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle)), _cache);
        Title = Loc.GetString("wg-powder-toy-title");
        MinSize = SmallestSize;
        var room = UserInterfaceManager.WindowRoot.Size;
        SetSize = room.X > 0 ? Vector2.Max(SmallestSize, Vector2.Min(PreferredSize, room)) : PreferredSize;

        _pause = new PowderToyButton("pause", Loc.GetString("wg-powder-toy-pause"))
        {
            ToggleMode = true,
            ToolTip = Loc.GetString("wg-powder-toy-pause-tip"),
        };
        _pause.OnToggled += args => SetPaused(args.Pressed);

        _step = new PowderToyButton("forward-step", Loc.GetString("wg-powder-toy-step"))
        {
            ToolTip = Loc.GetString("wg-powder-toy-step-tip"),
        };
        _step.OnPressed += _ =>
        {
            SetPaused(true);
            Screen.Session?.Step();
        };

        _clear = new WGWarnButton { Warning = Loc.GetString("wg-powder-toy-clear-warning") };
        _clear.OnConfirmed += _ =>
        {
            Screen.Painted = false;
            Screen.Session?.Replace(sim => sim.Clear());
        };
        _clearIcon = FontAwesome.WGFontAwesome.Label("trash-can", 10);
        _clearIcon.HorizontalAlignment = HAlignment.Left;
        _clearIcon.VerticalAlignment = VAlignment.Center;
        _clear.AddChild(_clearIcon);

        _share = new PowderToyButton("share-nodes", Loc.GetString("wg-powder-toy-share")) { ToolTip = Loc.GetString("wg-powder-toy-share-tip") };
        _share.OnPressed += _ => OpenShare();
        _browse = new PowderToyButton("images", Loc.GetString("wg-powder-toy-gallery")) { ToolTip = Loc.GetString("wg-powder-toy-gallery-tip") };
        _browse.OnPressed += _ => OpenGallery();

        Screen.Started += OnStarted;
        Screen.Failed += OnFailed;
        Screen.PausePressed += () => SetPaused(!_paused);
        _hints = BuildHints();
        _failed = BuildFailed();
        Screen.AddChild(_hints);
        Screen.AddChild(_failed);

        var toolbar = Row(4);
        toolbar.AddChild(_pause);
        toolbar.AddChild(_step);
        toolbar.AddChild(_clear);
        toolbar.AddChild(Divider());
        AddMenus(toolbar);

        _side = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Children = { BuildSections(), BuildBrush() },
        };

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                toolbar,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 8,
                    VerticalExpand = true,
                    Children = { Screen, _side },
                },
                BuildInfo(),
                BuildPalette(),
            },
        });

        FitWidth();
        ShowSection(PowderMenu.Powders);
    }

    public override void Close()
    {
        CloseMenus();
        _gallery?.Close();
        _sharing?.Close();
        base.Close();
    }

    /// <summary>Opens the shared gallery, or brings it to the front.</summary>
    public void OpenGallery(PowderGallerySort? sort = null)
    {
        if (_gallery is not { IsOpen: true })
        {
            _gallery = new PowderGalleryWindow(this, _style);
            _gallery.OpenCentered();
        }

        _gallery.MoveToFront();
        if (sort != null)
            _gallery.Show(sort.Value);
    }

    /// <summary>Replaces what is on screen with a creation, along with its physics options.</summary>
    public void OpenCreation(PowderSnapshot save)
    {
        if (Screen.HasFailed)
            Screen.Restart();

        Screen.Painted = true;
        Screen.Session?.Replace(sim => PowderSave.Load(sim, save));
        _gravity = save.GravityMode;
        _edge = save.EdgeMode;
        _heat.Pressed = save.AmbientHeat;
        _newtonian.Pressed = save.NewtonianGravity;
        _level.Pressed = save.WaterEqualTest;
        ApplyPhysics();
        SetPaused(false);
        MoveToFront();
    }

    private void OpenShare()
    {
        _sharing?.Close();
        _sharing = new PowderShareWindow(this, _style);
        _sharing.OpenCentered();
    }

    protected override void Resized()
    {
        base.Resized();

        var roomy = Width >= RoomyWidth;
        if (roomy == _roomy)
            return;

        _roomy = roomy;
        FitWidth();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _hints.Visible = !Screen.Painted && !Screen.HasFailed && Screen.Session is { ParticleCount: 0 };
        UpdateSpeed(args.DeltaSeconds);
        UpdateInfo(args.DeltaSeconds);
    }

    /// <summary>Shows or hides the words on buttons, for the width there is.</summary>
    private void FitWidth()
    {
        _pause.Caption.Visible = _roomy;
        _step.Caption.Visible = _roomy;
        _clear.Text = _roomy ? Loc.GetString("wg-powder-toy-clear") : string.Empty;
        _clear.Label.Margin = _roomy ? new Thickness(20, 0, 0, 0) : new Thickness(12, 0, 0, 0);
        _clear.ToolTip = _roomy ? null : Loc.GetString("wg-powder-toy-clear");
        _viewWord.Visible = _roomy;
        _share.Caption.Visible = _roomy;
        _browse.Caption.Visible = _roomy;
        _side.SetWidth = _roomy ? SideWidth : float.NaN;
        _brushPanel.Visible = _roomy;
        _search.SetWidth = _roomy ? 200 : 150;
        foreach (var button in _sections.Values)
        {
            button.Caption.Visible = _roomy;
        }
    }

    private void SetPaused(bool paused)
    {
        if (Screen.HasFailed)
            paused = false;

        _paused = paused;
        _pause.Pressed = paused;
        _pause.Caption.Text = Loc.GetString(paused ? "wg-powder-toy-resume" : "wg-powder-toy-pause");
        FontAwesome.WGFontAwesome.SetIcon(_pause.Icon, paused ? "play" : "pause", 10);
        if (Screen.Session is { } session)
            session.Paused = paused;
    }

    private void OnStarted(PowderToySession session)
    {
        _failed.Visible = false;
        _times = session.Listen();
        session.View = _view;
        session.Thumbnails = _viewMenu.Visible;
        ApplyPhysics();
        SetPaused(false);
    }

    private void OnFailed()
    {
        _failed.Visible = true;
        SetPaused(false);
    }

    /// <summary>How to play, over the empty screen until something is painted.</summary>
    private Control BuildHints()
    {
        var grid = new GridContainer
        {
            Columns = 2,
            HSeparationOverride = 16,
            VSeparationOverride = 10,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        foreach (var hint in new[] { "left", "right", "wheel", "space" })
        {
            grid.AddChild(new Label
            {
                Text = Loc.GetString($"wg-powder-toy-hint-{hint}"),
                Align = Label.AlignMode.Right,
                FontOverride = _style.Mono,
            });
            grid.AddChild(_style.Muted(Loc.GetString($"wg-powder-toy-hint-{hint}-desc")));
        }

        return grid;
    }

    private Control BuildFailed()
    {
        var restart = new PowderToyButton("rotate-right", Loc.GetString("wg-powder-toy-restart"))
        {
            HorizontalAlignment = HAlignment.Left,
            Margin = new Thickness(0, 8, 0, 0),
        };
        restart.OnPressed += _ => Screen.Restart();

        var icon = FontAwesome.WGFontAwesome.Label("triangle-exclamation", 12);
        icon.FontColorOverride = _style.Skin.Danger;
        var title = new Label { Text = Loc.GetString("wg-powder-toy-failed-title"), StyleClasses = { StyleBase.StyleClassLabelHeading } };
        title.FontColorOverride = _style.Skin.Danger;
        var text = new RichTextLabel();
        text.SetMessage(Loc.GetString("wg-powder-toy-failed"));

        var heading = Row(8);
        heading.AddChild(icon);
        heading.AddChild(title);
        return new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterMode.Stop,
            PanelOverride = new StyleBoxFlat(_style.Skin.Ink.WithAlpha(0.78f)),
            Children =
            {
                new PanelContainer
                {
                    SetWidth = 350,
                    HorizontalAlignment = HAlignment.Center,
                    VerticalAlignment = VAlignment.Center,
                    PanelOverride = _style.Panel(_style.Skin.GlassRaised, _style.Skin.Danger, 16),
                    Children =
                    {
                        new BoxContainer
                        {
                            Orientation = BoxContainer.LayoutOrientation.Vertical,
                            SeparationOverride = 6,
                            Children = { heading, text, restart },
                        },
                    },
                },
            },
        };
    }

    private Control Divider()
    {
        return new PanelContainer
        {
            PanelOverride = new StyleBoxFlat(_style.Skin.Edge),
            SetSize = new Vector2(1, 18),
            Margin = new Thickness(4, 0),
            VerticalAlignment = VAlignment.Center,
        };
    }

    private static BoxContainer Row(int separation)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = separation,
        };
    }
}
