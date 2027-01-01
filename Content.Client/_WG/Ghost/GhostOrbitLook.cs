using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu's fonts, boxes, marks and colours in one skin. The casing and the readout are the skin's old equipment; the
/// bar, the selection and an opened row are new glass bolted onto it. Colour comes in four families, each beside a word or an
/// icon: a company's own for whose something is, the skin's spectrum for what kind of thing it is, good to danger for health,
/// and the new-era accent for what the player picked.
/// </summary>
public sealed class GhostOrbitLook
{
    /// <summary>How much of a colour washes over a header, and how much more under the pointer.</summary>
    private const float HueWash = 0.14f;
    private const float CompanyWash = 0.22f;
    private const float HoverWash = 0.06f;

    /// <summary>The limits of the player's settings.</summary>
    public const float MinTextScale = 0.7f;
    public const float MaxTextScale = 1.6f;
    public const int MinIcon = 16;
    public const int MaxIcon = 48;
    public const int MaxSpacing = 12;
    public const int MaxColumns = 3;

    /// <summary>The least contrast a coloured mark has with the readout.</summary>
    private const float MarkContrast = 3f;

    public readonly WolfgateSkin Skin;

    /// <summary>The player's settings: how much larger than usual text is, and the icon, spacing and columns of the entries.</summary>
    public readonly float TextScale;
    public readonly int IconSize;
    public readonly int Spacing;
    public readonly int Columns;

    public readonly Font Title;
    public readonly Font Heading;
    public readonly Font Body;
    public readonly Font KeyFont;
    public readonly Font Mono;

    public readonly StyleBox Casing;
    public readonly Texture Clamp;
    public readonly StyleBox Plate;
    public readonly StyleBox Readout;
    public readonly StyleBox RowPicked;
    public readonly StyleBox Glass;

    /// <summary>A picked entry with all that is unfolded from it, and the lines inside it.</summary>
    public readonly StyleBox RowBlock;
    public readonly StyleBox RowInBlock;

    /// <summary>A tab that isn't in use, one under the pointer, and the one in use, which is part of the readout below it.</summary>
    public readonly StyleBox Tab;
    public readonly StyleBox TabHover;
    public readonly StyleBox TabInUse;

    /// <summary>An icon button that is switched on, and one that is not.</summary>
    public readonly StyleBox KeyOn;
    public readonly StyleBox KeyOff;

    /// <summary>Whether the casing has seen use, as the retro one has.</summary>
    public bool Worn => Skin == WolfgateSkins.Retro;

    /// <summary>The colour of the one key on a worn casing that came off some other machine.</summary>
    public Color OddKey => Color.InterpolateBetween(Skin.ButtonDefault, Skin.Good, 0.2f);

    private readonly IPrototypeManager _prototypes;
    private readonly SpriteSystem _sprite;

    // The same few colours come back for hundreds of rows.
    private readonly Dictionary<Color, Color> _marks = new();
    private readonly Dictionary<(Color Edge, bool Hover), StyleBox> _rows = new();
    private readonly Dictionary<(Color Tint, float Wash), StyleBox> _headers = new();

    public GhostOrbitLook(IEntityManager entities)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _sprite = entities.System<SpriteSystem>();
        var cfg = IoCManager.Resolve<IConfigurationManager>();
        Skin = WolfgateSkins.Get(cfg.GetCVar(WolfgateCVars.UiStyle));
        TextScale = Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.TextScale), MinTextScale, MaxTextScale);
        IconSize = Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.IconSize), MinIcon, MaxIcon);
        Spacing = Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.Spacing), 0, MaxSpacing);
        Columns = Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.ListColumns), 1, MaxColumns);

        Title = cache.GetFont(Skin.DisplayFonts, Scaled(15));
        Heading = cache.GetFont(Skin.DisplayFonts, Scaled(14));

        // What both skins' stylesheet sets body text and small buttons in. MenuFonts is for large menu entries and instruments.
        Body = cache.NotoStack(size: Scaled(13));
        KeyFont = cache.NotoStack(size: Scaled(11));
        Mono = cache.GetFont(Skin.MonoFonts, Scaled(11));

        // The chipped corner takes up 16 pixels of the texture.
        var casing = new StyleBoxTexture { Texture = cache.GetTexture(Skin.TexturePath + "casing.png") };
        casing.SetPatchMargin(StyleBox.Margin.All, 18);
        casing.SetContentMarginOverride(StyleBox.Margin.All, 6);
        Casing = casing;
        Clamp = cache.GetTexture(Skin.TexturePath + "casing_clamp.png");

        Plate = Flat(Skin.GlassRaised, Skin.Edge, new Thickness(0, 0, 0, 1), 8, 4);
        Readout = Flat(Skin.Ink, Skin.EdgeSoft, new Thickness(1), 0, 0);
        RowPicked = Flat(Skin.NewEraGlass, Skin.NewEra, new Thickness(3, 1, 1, 1), 8, Spacing);
        RowBlock = Flat(Skin.NewEraGlass, Skin.NewEra, new Thickness(3, 1, 1, 1), 0, 0);
        RowInBlock = Flat(Color.Transparent, Color.Transparent, new Thickness(3, 0, 0, 0), 8, Spacing);
        Glass = Flat(Skin.NewEraGlass, Skin.NewEra, new Thickness(1), 9, 6);
        Tab = Flat(Skin.GlassRaised, Skin.Edge, new Thickness(1, 1, 1, 0), 8, 5);
        TabHover = Flat(Skin.GlassLight, Skin.EdgeLight, new Thickness(1, 1, 1, 0), 8, 5);
        TabInUse = Flat(Skin.Ink, Skin.Accent, new Thickness(1, 3, 1, 0), 8, 5);
        KeyOff = Flat(Color.Transparent, Color.Transparent, new Thickness(0, 0, 0, 2), 4, 2);
        KeyOn = Flat(Skin.GlassLight, Skin.NewEra, new Thickness(0, 0, 0, 2), 4, 2);
    }

    private static StyleBoxFlat Flat(Color background, Color border, Thickness thickness, float horizontal, float vertical)
    {
        var box = new StyleBoxFlat { BackgroundColor = background, BorderColor = border, BorderThickness = thickness };
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, horizontal);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, vertical);
        return box;
    }

    /// <summary>Whether the player's skin and sizes are still those this was made with.</summary>
    public bool IsCurrent(IConfigurationManager cfg)
    {
        return Skin == WolfgateSkins.Get(cfg.GetCVar(WolfgateCVars.UiStyle))
            && MathF.Abs(TextScale - Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.TextScale), MinTextScale, MaxTextScale)) < 0.001f
            && IconSize == Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.IconSize), MinIcon, MaxIcon)
            && Spacing == Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.Spacing), 0, MaxSpacing)
            && Columns == Math.Clamp(cfg.GetCVar(WGGhostMenuCVars.ListColumns), 1, MaxColumns);
    }

    /// <summary>A size of text or of an icon in it at the player's scale.</summary>
    public int Scaled(int size) => Math.Max(6, (int) MathF.Round(size * TextScale));

    /// <summary>A line of text that always shows whole.</summary>
    public Label Text(Color color, Font? font = null)
    {
        return new Label { FontColorOverride = color, FontOverride = font ?? Body };
    }

    /// <summary>A line of text that takes what room there is, asks for none and is cut with an ellipsis.</summary>
    public GhostOrbitText Fitted(Color color, Font? font = null, bool tip = false)
    {
        return new GhostOrbitText { FontColorOverride = color, FontOverride = font ?? Body, HorizontalExpand = true, TipWhenCut = tip };
    }

    /// <summary>
    /// Gives a control its place among its siblings. The engine changes the order without laying the parent out again, so by
    /// itself a new order isn't seen until something else changes there.
    /// </summary>
    public static void MoveTo(Control control, int index)
    {
        if (control.GetPositionInParent() == index)
            return;

        control.SetPositionInParent(index);
        control.Parent?.InvalidateArrange();
    }

    /// <summary>Changes a label only when it says something else, so an update that brings nothing new costs no layout.</summary>
    public static void Set(Label label, string text)
    {
        if (label.Text != text)
            label.Text = text;
    }

    /// <summary>A row of controls with a gap between them.</summary>
    public static BoxContainer Across(int gap = 6)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = gap };
    }

    /// <summary>A column of controls with a gap between them.</summary>
    public static BoxContainer Down(int gap = 0)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap };
    }

    /// <summary>The gap between buttons in a row.</summary>
    public const int KeyGap = 4;

    public static WrapContainer Wrap(int gap = KeyGap)
    {
        return new WrapContainer { SeparationOverride = gap, CrossSeparationOverride = gap };
    }

    /// <summary>A small button with a caption.</summary>
    public Button Key(string text, Action pressed, string? tooltip = null, bool toggle = false)
    {
        var key = new Button { Text = text, ToolTip = tooltip, ToggleMode = toggle };
        key.AddStyleClass("ButtonSmall");
        key.Label.FontOverride = KeyFont;
        key.OnPressed += _ => pressed();
        return key;
    }

    /// <summary>A button with nothing but an icon on it, whose tooltip says what it does.</summary>
    public ContainerButton IconKey(string icon, string tooltip, Action pressed)
    {
        var label = WGFontAwesome.Label(icon, Scaled(13));
        label.FontColorOverride = Skin.TextMuted;
        var key = new ContainerButton
        {
            StyleBoxOverride = KeyOff,
            ToolTip = tooltip,
            VerticalAlignment = Control.VAlignment.Center,
            Children = { label },
        };
        key.OnMouseEntered += _ => label.FontColorOverride = Skin.NewEra;
        key.OnMouseExited += _ => label.FontColorOverride = Skin.TextMuted;
        key.OnPressed += _ => pressed();
        return key;
    }

    /// <summary>A thin health bar; <see cref="SetHealth"/> fills it.</summary>
    public ProgressBar HealthBar(float width)
    {
        return new ProgressBar
        {
            MinValue = 0f,
            MaxValue = 1f,
            MinWidth = width,
            SetHeight = 8,
            VerticalAlignment = Control.VAlignment.Center,
            BackgroundStyleBoxOverride = new StyleBoxFlat(Skin.EdgeSoft),
            ForegroundStyleBoxOverride = new StyleBoxFlat(Skin.Good),
        };
    }

    public void SetHealth(ProgressBar bar, float? damage)
    {
        bar.Visible = damage != null;
        if (damage is not { } lost)
            return;

        bar.Value = 1f - lost;
        if (bar.ForegroundStyleBoxOverride is StyleBoxFlat fill)
            fill.BackgroundColor = HealthColor(lost);
    }

    public Color HealthColor(float damage)
    {
        return damage < 0.5f
            ? Color.InterpolateBetween(Skin.Good, Skin.Caution, damage * 2f)
            : Color.InterpolateBetween(Skin.Caution, Skin.Danger, (damage - 0.5f) * 2f);
    }

    /// <summary>A family of colour in this skin's own shade. It can be read as text on the skin's glass.</summary>
    public Color Hue(WGGhostHue hue) => hue == WGGhostHue.None ? Skin.TextMuted : Skin.Spectrum[(int) hue - 1];

    /// <summary>A company's colour, lightened as far as it takes to show on the readout. Some are nearly black.</summary>
    public Color Mark(Color color)
    {
        if (_marks.TryGetValue(color, out var known))
            return known;

        var mark = color.WithAlpha(1f);
        for (var i = 0; i < 10 && Contrast(mark, Skin.Ink) < MarkContrast; i++)
        {
            mark = Color.InterpolateBetween(mark, Skin.Text, 0.1f);
        }

        _marks[color] = mark;
        return mark;
    }

    private static float Contrast(Color one, Color other)
    {
        var a = Luminance(one);
        var b = Luminance(other);
        return (MathF.Max(a, b) + 0.05f) / (MathF.Min(a, b) + 0.05f);
    }

    private static float Luminance(Color color)
    {
        var linear = Color.FromSrgb(color);
        return 0.2126f * linear.R + 0.7152f * linear.G + 0.0722f * linear.B;
    }

    /// <summary>The section of the Places tab a target is in.</summary>
    public WGGhostPlacesPrototype? Section(GhostOrbitTarget target)
    {
        return target.Section is { } id && _prototypes.TryIndex(id, out var section) ? section : null;
    }

    /// <summary>The colour down the edge of a target's row: whose it is, else what kind of thing it is.</summary>
    public Color Edge(GhostOrbitTarget target)
    {
        if (target.Category == GhostOrbitCategory.Interest)
            return KindColor(target.Kind);
        if (target.FactionColor is { } company)
            return Mark(company);

        return target.Category switch
        {
            GhostOrbitCategory.Ghost => Hue(WGGhostHue.Blue),
            GhostOrbitCategory.Place or GhostOrbitCategory.PlanetPoi => Hue(Section(target)?.Hue ?? WGGhostHue.None),
            _ => Skin.EdgeSoft,
        };
    }

    /// <summary>A row's box, with its edge in a colour.</summary>
    public StyleBox RowBox(Color edge, bool hover)
    {
        if (_rows.TryGetValue((edge, hover), out var known))
            return known;

        var box = Flat(hover ? Skin.GlassRaised : Color.Transparent, edge, new Thickness(3, 0, 0, 0), 8, Spacing);
        _rows[(edge, hover)] = box;
        return box;
    }

    /// <summary>The plate of a group: washed in its company's colour, or in the colour of its kind.</summary>
    public StyleBox HeaderBox(GhostOrbitGroup group, bool hover)
    {
        var tint = group.TagColor is { } company ? Mark(company) : Hue(group.Hue);
        var wash = (group.TagColor != null ? CompanyWash : HueWash) + (hover ? HoverWash : 0f);
        if (_headers.TryGetValue((tint, wash), out var known))
            return known;

        var box = Flat(Color.InterpolateBetween(Skin.GlassRaised, tint, wash), tint, new Thickness(5, 0, 0, 0), 9, 3);
        _headers[(tint, wash)] = box;
        return box;
    }

    /// <summary>The colour of a group's name. On a company's wash only the skin's text is sure to be readable.</summary>
    public Color HeaderText(GhostOrbitGroup group)
    {
        return group.TagColor != null || group.Hue == WGGhostHue.None ? Skin.Text : Hue(group.Hue);
    }

    public Color StatusColor(GhostOrbitTarget target)
    {
        if (target.Disconnected)
            return Hue(WGGhostHue.Violet);

        return target.Category switch
        {
            GhostOrbitCategory.Critical => Skin.Danger,
            GhostOrbitCategory.Xenonid => Hue(WGGhostHue.Teal),
            _ => Skin.TextMuted,
        };
    }

    public Color KindColor(WGLiveEventKind kind)
    {
        return Hue(kind switch
        {
            WGLiveEventKind.Fight => WGGhostHue.Red,
            WGLiveEventKind.Hazard => WGGhostHue.Orange,
            WGLiveEventKind.Nuclear => WGGhostHue.Yellow,
            WGLiveEventKind.Casualty => WGGhostHue.Green,
            WGLiveEventKind.Uncanny => WGGhostHue.Violet,
            WGLiveEventKind.Crowd => WGGhostHue.Blue,
            WGLiveEventKind.Ping => WGGhostHue.Teal,
            _ => WGGhostHue.None,
        });
    }

    /// <summary>The job, caste or prototype icon of a target, or null for a glyph from <see cref="Glyph"/>.</summary>
    public Texture? Icon(GhostOrbitTarget target)
    {
        if (Content.Client._WG.Companies.WGCompanyRankIcons.Get(target.CompanyRank) is { } rankIcon)
            return rankIcon;
        if (target.JobIcon is { } job && _prototypes.TryIndex(job, out var jobIcon))
            return _sprite.Frame0(jobIcon.Icon);

        // Of the rest only a body or a thing has a picture worth showing. A warp point's is a mapper's cross.
        if (!GhostOrbitModel.IsPerson(target) && target.Category is not (GhostOrbitCategory.Npc or GhostOrbitCategory.Object))
            return null;

        return target.Prototype is { } proto && _prototypes.HasIndex<EntityPrototype>(proto) ? _sprite.GetPrototypeIcon(proto).Default : null;
    }

    /// <summary>The Font Awesome icon that stands for a target with no picture of its own.</summary>
    public string Glyph(GhostOrbitTarget target)
    {
        return target.Category switch
        {
            GhostOrbitCategory.Interest => target.Kind switch
            {
                WGLiveEventKind.Fight => "crosshairs",
                WGLiveEventKind.Hazard => "explosion",
                WGLiveEventKind.Nuclear => "radiation",
                WGLiveEventKind.Casualty => "heart-pulse",
                WGLiveEventKind.Uncanny => "hurricane",
                WGLiveEventKind.Crowd => "users",
                WGLiveEventKind.Ping => "bullhorn",
                _ => "bell",
            },
            GhostOrbitCategory.Ship => "shuttle-space",
            GhostOrbitCategory.Location => "location-dot",
            GhostOrbitCategory.Ghost => "ghost",
            GhostOrbitCategory.Npc => "paw",
            _ => Section(target)?.Icon ?? "user",
        };
    }

    /// <summary>The width of the dock: for each column of entries, and for larger text.</summary>
    public float DockWidth => ColumnsWidth + GhostOrbitRoom.DockWidth * Widening;

    /// <summary>The width of the columns of entries beside the first.</summary>
    public float ColumnsWidth => (Columns - 1) * 300f * Widening;

    private float Widening => MathF.Max(1f, (1f + TextScale) / 2f);

    /// <summary>How long ago something began, in the largest unit that fits and in as few letters as a row has room for.</summary>
    public static string Age(TimeSpan since)
    {
        if (since.TotalMinutes < 1)
            return Loc.GetString("wg-ghost-orbit-age-now");

        return since.TotalHours < 1
            ? Loc.GetString("wg-ghost-orbit-age-minutes", ("minutes", (int) since.TotalMinutes))
            : Loc.GetString("wg-ghost-orbit-age-hours", ("hours", (int) since.TotalHours));
    }

    /// <summary>A sum in thalers.</summary>
    public static string Money(int thalers) => Loc.GetString("wg-ghost-orbit-money", ("amount", thalers.ToString("N0")));

    /// <summary>How far off something is, in metres or whole kilometres.</summary>
    public static string Distance(float metres)
    {
        return metres < 1000f
            ? Loc.GetString("wg-ghost-orbit-distance", ("metres", (int) metres))
            : Loc.GetString("wg-ghost-orbit-distance-km", ("km", (int) MathF.Round(metres / 1000f)));
    }
}

/// <summary>A faction's few letters beside a strip of its own colour. The letters keep the skin's, so any colour can be read.</summary>
public sealed class GhostOrbitTag : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly Label _text;
    private readonly StyleBoxFlat _strip;

    public GhostOrbitTag(GhostOrbitLook look)
    {
        _look = look;
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 3;
        VerticalAlignment = VAlignment.Center;
        _strip = new StyleBoxFlat(look.Skin.EdgeLight);
        AddChild(new PanelContainer { PanelOverride = _strip, SetSize = new Vector2(4, look.Scaled(13)), VerticalAlignment = VAlignment.Center });
        _text = look.Text(look.Skin.Text, look.Mono);
        AddChild(_text);
    }

    public void Set(string? tag, Color? color)
    {
        Visible = tag != null;
        GhostOrbitLook.Set(_text, tag ?? string.Empty);
        _strip.BackgroundColor = color is { } company ? _look.Mark(company) : _look.Skin.EdgeLight;
    }
}

/// <summary>One of the menu's tabs: an icon, a name and, during a search, how many it found.</summary>
public sealed class GhostOrbitTabButton : ContainerButton
{
    private readonly GhostOrbitLook? _look;
    private readonly Label? _icon;
    private readonly Label? _text;
    private bool _inUse;

    /// <summary>What the tab says.</summary>
    public string Caption => _text?.Text ?? string.Empty;

    public GhostOrbitTabButton(GhostOrbitLook look, string icon)
    {
        _look = look;
        HorizontalExpand = true;
        var line = GhostOrbitLook.Across(6);
        line.HorizontalAlignment = HAlignment.Center;
        AddChild(line);
        _icon = WGFontAwesome.Label(icon, look.Scaled(13));
        _text = look.Text(look.Skin.Text, look.Heading);
        line.AddChild(_icon);
        line.AddChild(_text);
        Paint();
    }

    public void Set(string text, bool inUse)
    {
        if (_text != null)
            GhostOrbitLook.Set(_text, text);
        _inUse = inUse;
        Paint();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        Paint();
    }

    private void Paint()
    {
        // The base constructor comes here before there is anything to paint.
        if (_look is not { } look || _icon == null || _text == null)
            return;

        StyleBoxOverride = _inUse ? look.TabInUse : DrawMode == DrawModeEnum.Normal ? look.Tab : look.TabHover;
        _text.FontColorOverride = _inUse ? look.Skin.Accent : look.Skin.Text;
        _icon.FontColorOverride = _inUse ? look.Skin.Accent : look.Skin.TextMuted;
    }
}
