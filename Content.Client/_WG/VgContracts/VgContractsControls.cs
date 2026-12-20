using System.Globalization;
using System.Numerics;
using Content.Client._WG.PdaUi;
using Content.Client.Stylesheets;
using Content.Shared._WG.VgContracts;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.VgContracts;

/// <summary>Colours, faces and wording shared by the app's pages. Everything under the band is the PDA's own palette.</summary>
public static class VgStyle
{
    /// <summary>The Viper Group's company red, for the band and for marks.</summary>
    public static readonly Color Viper = Color.FromHex("#B82121");
    public static readonly Color ViperDark = Color.FromHex("#7A1616");
    public static readonly Color ViperSoft = Color.FromHex("#F8E4E4");
    public static readonly Color GoHover = Color.FromHex("#7A5622");

    private static IResourceCache Cache => IoCManager.Resolve<IResourceCache>();

    public static Font Mono(int size) => PdaPalette.Mono(Cache, size);
    public static Font Sans(int size) => PdaPalette.Sans(Cache, size);
    public static Font Bold(int size) => Cache.NotoStack(variation: "Bold", size: size);
    public static Font Italic(int size) => PdaPalette.SansItalic(Cache, size);
    public static Font Display(int size) => PdaPalette.Display(Cache, size);

    /// <summary>A sum with its thousands set apart, the same on every machine.</summary>
    public static string Money(long amount) => amount.ToString("N0", CultureInfo.InvariantCulture);

    public static string Kind(WGVgContractKind kind) =>
        Loc.GetString($"wg-vg-contracts-ui-kind-{kind.ToString().ToLowerInvariant()}");

    public static string Mode(WGVgPayMode mode) =>
        Loc.GetString($"wg-vg-contracts-ui-mode-{mode.ToString().ToLowerInvariant()}");

    public static Label Text(string text, Font font, Color color, bool expand = false)
    {
        return new Label
        {
            Text = text,
            FontOverride = font,
            FontColorOverride = color,
            ClipText = expand,
            HorizontalExpand = expand,
            VerticalAlignment = Control.VAlignment.Center,
        };
    }

    /// <summary>Plain text in one colour that wraps to its container's width. The text is never read as markup.</summary>
    public static RichTextLabel Wrapped(string text, Color color, bool italic = false)
    {
        var body = FormattedMessage.EscapeText(text);
        if (italic)
            body = $"[italic]{body}[/italic]";

        var label = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(6, 0) };
        label.SetMessage(FormattedMessage.FromMarkupOrThrow($"[font size=10][color={color.ToHex()}]{body}[/color][/font]"));
        return label;
    }

    public static BoxContainer Row(int gap = 4)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = gap,
        };
    }

    public static BoxContainer Column(int gap = 4)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = gap,
        };
    }

    public static StyleBoxFlat Box(Color fill, Color line)
    {
        return PdaPalette.Box(fill, line, new Thickness(1), new Thickness(6, 3));
    }

    /// <summary>A label and its value on one line, as the letter of a contract lists them.</summary>
    public static BoxContainer Fact(string key, string value, Color color, bool mono = true)
    {
        var row = Row(8);
        row.Margin = new Thickness(6, 0);
        var name = Text(key, Sans(10), PdaPalette.TextMuted);
        name.MinWidth = 110;
        row.AddChild(name);
        row.AddChild(Text(value, mono ? Mono(10) : Bold(10), color, true));
        return row;
    }

    /// <summary>A text field in the PDA's input style.</summary>
    public static LineEdit Field(string hint, int max)
    {
        var edit = new LineEdit
        {
            PlaceHolder = hint,
            HorizontalExpand = true,
            MinHeight = 22,
            IsValid = text => text.Length <= max,
        };
        edit.AddStyleClass(PdaAppTheme.InputClass);
        return edit;
    }
}

/// <summary>A flat PDA button in one of the app's looks. Lit shows it as the chosen one of a set.</summary>
public sealed class VgButton : ContainerButton
{
    public enum Look : byte
    {
        Plain,

        /// <summary>The step that moves the contract forward.</summary>
        Go,

        /// <summary>A step that marks someone or cannot be taken back.</summary>
        Red,
    }

    private readonly StyleBoxFlat _box = PdaPalette.Box(PdaPalette.Primary, PdaPalette.BorderLight, new Thickness(1));
    private readonly Label _label;
    private readonly bool _ready;
    private readonly Look _look;
    private bool _lit;

    public VgButton(string text, Look look = Look.Plain)
    {
        _look = look;
        MinHeight = 22;
        AddChild(new PanelContainer { PanelOverride = _box });
        _label = new Label
        {
            Text = text,
            FontOverride = VgStyle.Mono(10),
            Align = Label.AlignMode.Center,
            Margin = new Thickness(8, 1),
            VerticalAlignment = VAlignment.Center,
        };
        AddChild(_label);
        _ready = true;
        Refresh();
    }

    public string Text
    {
        get => _label.Text ?? string.Empty;
        set => _label.Text = value;
    }

    public bool Lit
    {
        get => _lit;
        set
        {
            _lit = value;
            Refresh();
        }
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (_ready)
            Refresh();
    }

    private void Refresh()
    {
        if (Disabled)
        {
            Paint(PdaPalette.Surface, PdaPalette.Border, PdaPalette.TextDim);
            return;
        }

        var hover = DrawMode == DrawModeEnum.Hover;
        if (_look == Look.Red)
            Paint(hover ? VgStyle.Viper : VgStyle.ViperDark, VgStyle.Viper, Color.White);
        else if (_lit || _look == Look.Go || DrawMode == DrawModeEnum.Pressed)
            Paint(hover ? VgStyle.GoHover : PdaPalette.Pressed, PdaPalette.AccentDim, PdaPalette.Accent);
        else
            Paint(hover ? PdaPalette.Hover : PdaPalette.Primary, PdaPalette.BorderLight, PdaPalette.Text);
    }

    private void Paint(Color fill, Color line, Color ink)
    {
        _box.BackgroundColor = fill;
        _box.BorderColor = line;
        _label.FontColorOverride = ink;
    }
}

/// <summary>The bar over a part of a page: its title on the left and one figure on the right.</summary>
public sealed class VgSectionBar : PanelContainer
{
    private readonly Label _title;
    private readonly Label _side;

    public VgSectionBar(string title, string side = "", Color? sideColor = null)
    {
        HorizontalExpand = true;
        MinHeight = 22;
        var box = PdaPalette.Box(PdaPalette.SurfaceRaised, PdaPalette.SectionLine, new Thickness(0, 0, 0, 1), new Thickness(6, 2));
        PanelOverride = box;

        var row = VgStyle.Row();
        _title = VgStyle.Text(title, VgStyle.Display(11), PdaPalette.Accent, true);
        _side = VgStyle.Text(side, VgStyle.Mono(10), sideColor ?? PdaPalette.TextMuted);
        row.AddChild(_title);
        row.AddChild(_side);
        AddChild(row);
    }

    public string Title
    {
        set => _title.Text = value;
    }

    public string Side
    {
        set => _side.Text = value;
    }
}

/// <summary>The kind of a contract as a small outlined label. A cull is drawn in red.</summary>
public sealed class VgTag : PanelContainer
{
    public VgTag(WGVgContractKind kind)
    {
        var cull = kind == WGVgContractKind.Cull;
        VerticalAlignment = VAlignment.Center;
        PanelOverride = PdaPalette.Box(PdaPalette.Surface, cull ? PdaPalette.Bad : PdaPalette.AccentDim, new Thickness(1), new Thickness(5, 0));
        AddChild(VgStyle.Text(VgStyle.Kind(kind), VgStyle.Mono(9), cull ? PdaPalette.Bad : PdaPalette.Accent));
    }
}

/// <summary>One contract in a list: kind, what it is for, price, and where it stands.</summary>
public sealed class VgContractRow : ContainerButton
{
    private readonly StyleBoxFlat _box = VgStyle.Box(PdaPalette.Surface, PdaPalette.Border);
    private readonly bool _ready;

    /// <summary>The line at the lower right, which a countdown may rewrite each second.</summary>
    public readonly Label Status;

    public VgContractRow(WGVgContractView contract, string title, string sub, string status, Color statusColor)
    {
        HorizontalExpand = true;
        AddChild(new PanelContainer { PanelOverride = _box });

        var column = VgStyle.Column(2);
        column.Margin = new Thickness(6, 4);

        var top = VgStyle.Row(7);
        top.AddChild(new VgTag(contract.Kind));
        top.AddChild(VgStyle.Text(title, VgStyle.Bold(11), PdaPalette.Text, true));
        if (contract.Unread)
        {
            top.AddChild(new PanelContainer
            {
                PanelOverride = PdaPalette.Box(PdaPalette.Accent),
                MinSize = new Vector2(6, 6),
                VerticalAlignment = VAlignment.Center,
                ToolTip = Loc.GetString("wg-vg-contracts-ui-unread"),
            });
        }

        top.AddChild(VgStyle.Text(VgStyle.Money(contract.Price), VgStyle.Mono(11), PdaPalette.Accent));
        column.AddChild(top);

        var bottom = VgStyle.Row(8);
        bottom.AddChild(VgStyle.Text(sub, VgStyle.Sans(10), PdaPalette.TextMuted, true));
        Status = VgStyle.Text(status, VgStyle.Mono(9), statusColor);
        bottom.AddChild(Status);
        column.AddChild(bottom);

        AddChild(column);
        _ready = true;
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (!_ready)
            return;

        var hover = DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
        _box.BackgroundColor = hover ? PdaPalette.SurfaceRaised : PdaPalette.Surface;
        _box.BorderColor = hover ? PdaPalette.BorderLight : PdaPalette.Border;
    }
}

/// <summary>One line of a list inside a page: a name on the left and its state on the right.</summary>
public sealed class VgLine : PanelContainer
{
    public VgLine(string name, string state, Color stateColor)
    {
        HorizontalExpand = true;
        MinHeight = 20;
        PanelOverride = VgStyle.Box(PdaPalette.Surface, PdaPalette.Border);
        var row = VgStyle.Row(8);
        row.AddChild(VgStyle.Text(name, VgStyle.Sans(10), PdaPalette.Text, true));
        row.AddChild(VgStyle.Text(state, VgStyle.Mono(9), stateColor));
        AddChild(row);
    }
}

/// <summary>A target picked on the form, with a button that takes it off again.</summary>
public sealed class VgChip : PanelContainer
{
    public event Action? OnRemove;

    public VgChip(string name)
    {
        HorizontalExpand = true;
        MinHeight = 20;
        PanelOverride = PdaPalette.Box(PdaPalette.Surface, PdaPalette.Border, new Thickness(1), new Thickness(6, 1, 2, 1));
        var row = VgStyle.Row(4);
        row.AddChild(VgStyle.Text(name, VgStyle.Sans(10), PdaPalette.Text, true));

        var remove = new ContainerButton
        {
            MinSize = new Vector2(16, 16),
            VerticalAlignment = VAlignment.Center,
            ToolTip = Loc.GetString("wg-vg-contracts-ui-remove", ("name", name)),
        };
        remove.AddChild(new Label
        {
            Text = Loc.GetString("wg-vg-contracts-ui-remove-mark"),
            FontOverride = VgStyle.Mono(10),
            FontColorOverride = PdaPalette.Bad,
            Align = Label.AlignMode.Center,
        });
        remove.OnPressed += _ => OnRemove?.Invoke();
        row.AddChild(remove);
        AddChild(row);
    }
}

/// <summary>Someone who owes the Vipers: name, the contract, the sum, and what a Viper may do about it.</summary>
public sealed class VgDebtRow : PanelContainer
{
    /// <summary>The sum on the right, which a countdown may rewrite each second.</summary>
    public readonly Label Owes;

    public VgDebtRow(string name, string sub, string owes, Color line, params Control[] buttons)
    {
        HorizontalExpand = true;
        PanelOverride = VgStyle.Box(PdaPalette.Surface, line);

        var row = VgStyle.Row(8);
        var who = VgStyle.Column(1);
        who.AddChild(VgStyle.Text(name, VgStyle.Bold(11), PdaPalette.Text, true));
        who.AddChild(VgStyle.Text(sub, VgStyle.Sans(10), PdaPalette.TextMuted, true));
        row.AddChild(who);

        Owes = VgStyle.Text(owes, VgStyle.Mono(10), PdaPalette.Bad);
        row.AddChild(Owes);
        foreach (var button in buttons)
        {
            button.VerticalAlignment = VAlignment.Center;
            row.AddChild(button);
        }

        AddChild(row);
    }
}
