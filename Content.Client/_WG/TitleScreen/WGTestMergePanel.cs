using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.TitleScreen;

/// <summary>The lobby's list of the pull requests this build carries as test merges.</summary>
/// <remarks>
/// A row folds open on a click to show the pull request's "How to test" section. Two small icon buttons at its end open
/// the pull request on GitHub and its whole description. The box and its heading have a faint glow that swells slowly,
/// and holds steady under reduced motion. The row under the pointer glows round its edge. Hidden when the
/// build carries no test merges or while <see cref="Suppressed"/> is set.
/// </remarks>
public sealed partial class WGTestMergePanel : PanelContainer
{
    /// <summary>The heading whose section a folded-open row shows.</summary>
    public const string HowToTestHeading = "How to test";

    /// <summary>Names of a row's two buttons.</summary>
    public const string GitHubButton = "WGTestMergeGitHub";
    public const string DescriptionButton = "WGTestMergeDescription";

    /// <summary>Seconds one swell of the glow takes, and its dimmest point as a share of its brightest.</summary>
    private const float GlowPeriod = 5f;
    private const float GlowLow = 0.35f;

    /// <summary>How far the box's glow reaches, in UI units, and how strong it and the heading's get.</summary>
    private const float GlowReach = 10f;
    private const float BoxGlow = 0.2f;
    private const float HeadingGlow = 0.24f;

    /// <summary>The size of a row's icon buttons, and the gap before the first, in UI units.</summary>
    private const float ButtonWidth = 26f;
    private const float ButtonHeight = 24f;
    private const float ButtonGap = 6f;

    private static readonly Color Accent = Color.FromHex("#f0a830");
    private static readonly Color Muted = Color.FromHex("#9aa3ad");

    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly BoxContainer _rows;
    private readonly ScrollContainer _scroll;
    private readonly WGMenuGlow _rowGlow = new();
    private readonly Label _heading;
    private float _glowAge;
    private float _glow;
    private WGTitleScreenSystem? _system;
    private WGTestMergeWindow? _window;
    private bool _suppressed;

    /// <summary>Keeps the panel hidden.</summary>
    public bool Suppressed
    {
        get => _suppressed;
        set
        {
            _suppressed = value;
            UpdateVisible();
        }
    }

    /// <summary>Builds the panel's heading and its empty list.</summary>
    public WGTestMergePanel()
    {
        IoCManager.InjectDependencies(this);
        Visible = false;
        HorizontalExpand = true;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#12161fe6"),
            BorderColor = Accent,
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 12,
            ContentMarginRightOverride = 10,
            ContentMarginTopOverride = 8,
            ContentMarginBottomOverride = 10,
        };

        _heading = new Label
        {
            Text = Loc.GetString("wg-title-screen-test-merges"),
            StyleClasses = { "LabelHeading" },
            FontColorOverride = Accent,
        };
        _rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        _scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            ReturnMeasure = true,
            MaxHeight = 220,
            Margin = new Thickness(0, 4, 0, 0),
        };
        _scroll.AddChild(_rows);

        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        column.AddChild(_heading);
        column.AddChild(_scroll);
        // Behind the rows, and outside the scroll, which would cut the light off at its edges.
        AddChild(_rowGlow);
        AddChild(column);
    }

    /// <summary>Starts following the test merge list and fills the rows.</summary>
    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<WGTitleScreenSystem>();
        _system.TestMergesChanged += Rebuild;
        Rebuild();
    }

    /// <summary>Stops following the list and closes any description window it opened.</summary>
    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
            _system.TestMergesChanged -= Rebuild;
        _window?.Close();
    }

    /// <summary>Moves the glow's slow swell on.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _glowAge = (_glowAge + args.DeltaSeconds) % GlowPeriod;
        _glow = WGGlow.Still(_cfg) ? 0.6f : WGGlow.Breath(_glowAge, GlowPeriod, GlowLow);
        WGGlow.Letters(_heading, Accent, HeadingGlow * _glow);
    }

    /// <summary>Draws the glow round the box, then the box.</summary>
    protected override void Draw(DrawingHandleScreen handle)
    {
        WGGlow.Halo(handle, PixelSizeBox, Accent, BoxGlow * _glow, GlowReach * UIScale);
        base.Draw(handle);
    }

    /// <summary>Rebuilds a row for each test merge, and hides the panel when there are none.</summary>
    private void Rebuild()
    {
        _rowGlow.Clear();
        _rows.RemoveAllChildren();
        foreach (var pr in _system?.TestMerges ?? Array.Empty<WGTestMergeEntry>())
            _rows.AddChild(Row(pr));
        UpdateVisible();
    }

    private void UpdateVisible()
    {
        Visible = !_suppressed && _rows.ChildCount > 0;
    }

    /// <summary>One pull request's row: the folding title, its two icon buttons, and the notes under them.</summary>
    private Control Row(WGTestMergeEntry pr)
    {
        var chevron = new WGChevron { Color = Accent, VerticalAlignment = VAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        // Folded, the title is cut to the row and scrolls on hover; open, it wraps in full.
        var title = new WGMarqueeLabel { Text = pr.Title };
        var fullTitle = new RichTextLabel { HorizontalExpand = true, Visible = false };
        fullTitle.SetMessage(FormattedMessage.FromUnformatted(pr.Title));

        // The whole line folds the row open.
        var fold = new ContainerButton { HorizontalExpand = true, ToggleMode = true };
        var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        line.AddChild(chevron);
        line.AddChild(title);
        line.AddChild(fullTitle);
        fold.AddChild(line);
        title.Row = fold;
        _rowGlow.FollowRow(fold, Accent, _scroll);

        // Not a box container: a wrapped title asks for the whole row and would squeeze the buttons. They lie over the
        // row's end instead, with the title held clear of them.
        var buttons = Buttons(pr);
        fold.Margin = new Thickness(0, 0, buttons.ChildCount * ButtonWidth + ButtonGap, 0);
        var header = new Control();
        header.AddChild(fold);
        header.AddChild(buttons);

        var notes = new RichTextLabel { HorizontalExpand = true };
        notes.SetMessage(FormattedMessage.FromMarkupPermissive(Notes(pr)), tagsAllowed: null);

        var details = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Visible = false,
            Margin = new Thickness(20, 2, 0, 6),
        };
        details.AddChild(notes);

        fold.OnToggled += args =>
        {
            chevron.Open = args.Pressed;
            title.Visible = !args.Pressed;
            fullTitle.Visible = args.Pressed;
            details.Visible = args.Pressed;
        };

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        row.AddChild(header);
        row.AddChild(details);
        return row;
    }

    /// <summary>A row's buttons, joined in one strip like the chat's: its GitHub page, when it has one, and its description.</summary>
    private BoxContainer Buttons(WGTestMergeEntry pr)
    {
        var strip = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 0,
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Top,
        };

        var onGitHub = pr.Url.StartsWith(WGTestMergeWindow.LinkPrefix, StringComparison.Ordinal);
        if (onGitHub)
        {
            var url = pr.Url;
            var github = IconButton(GitHubButton, "github", WGFontAwesomeStyle.Brands, false, true,
                Loc.GetString("wg-title-screen-test-merge-open-pr-tooltip", ("number", pr.Number)));
            github.OnPressed += _ => IoCManager.Resolve<IUriOpener>().OpenUri(url);
            strip.AddChild(github);
        }

        var description = IconButton(DescriptionButton, "circle-question", WGFontAwesomeStyle.Solid, onGitHub, false,
            Loc.GetString("wg-title-screen-test-merge-description-tooltip", ("number", pr.Number)));
        description.OnPressed += _ => OpenWindow(pr);
        strip.AddChild(description);
        return strip;
    }

    /// <summary>A small icon button in the look of the chat input's, square on the sides that join a neighbour.</summary>
    private static Button IconButton(string name, string icon, WGFontAwesomeStyle style, bool openLeft, bool openRight, string tooltip)
    {
        var texture = IoCManager.Resolve<IResourceCache>().GetTexture("/Textures/Interface/Nano/button.svg.96dpi.png");
        var button = new Button
        {
            Name = name,
            ToolTip = tooltip,
            StyleClasses = { StyleNano.StyleClassChatFilterOptionButton },
            StyleBoxOverride = ChatInputBox.WgStripBox(texture, openLeft, openRight),
            MinHeight = ButtonHeight,
            SetWidth = ButtonWidth,
        };
        var glyph = WGFontAwesome.Label(icon, 12, style);
        glyph.HorizontalAlignment = HAlignment.Center;
        button.AddChild(glyph);
        return button;
    }

    /// <summary>The "How to test" section as markup, or a muted line saying there is none.</summary>
    public static string Notes(WGTestMergeEntry pr)
    {
        if (!string.IsNullOrWhiteSpace(pr.Body) && WGMarkdown.Section(pr.Body, HowToTestHeading) is { } section)
            return WGMarkdown.ToMarkup(section);

        // A cut description says so first: what the build kept may be blank while the notes came after it.
        var key = pr.Truncated ? "wg-title-screen-test-merge-notes-cut"
            : string.IsNullOrWhiteSpace(pr.Body) ? "wg-title-screen-test-merge-no-description"
            : "wg-title-screen-test-merge-no-test-notes";
        return $"[color={Muted.ToHex()}][italic]{FormattedMessage.EscapeText(Loc.GetString(key))}[/italic][/color]";
    }

    /// <summary>Opens the whole description in its own window, closing one already open.</summary>
    private void OpenWindow(WGTestMergeEntry pr)
    {
        _window?.Close();
        _window = new WGTestMergeWindow(pr);
        _window.OnClose += () => _window = null;
        _window.OpenCentered();
    }
}
