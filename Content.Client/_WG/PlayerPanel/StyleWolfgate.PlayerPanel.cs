using Content.Client._WG.PlayerPanel;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._WG.Stylesheets;

public sealed partial class StyleWolfgate
{
    private static readonly string[] PlayerPanelPseudos =
    {
        ContainerButton.StylePseudoClassNormal,
        ContainerButton.StylePseudoClassHover,
        ContainerButton.StylePseudoClassPressed,
        ContainerButton.StylePseudoClassDisabled,
    };

    /// <summary>The Player Panel: its fonts and colors, the boxes of its regions, and its rows and small buttons.</summary>
    private StyleRule[] PlayerPanelRules()
    {
        var small = _resCache.GetFont(new[]
        {
            "/Fonts/NotoSans/NotoSans-Regular.ttf",
            "/Fonts/NotoSans/NotoSansSymbols-Regular.ttf",
            "/Fonts/NotoSans/NotoSansSymbols2-Regular.ttf",
        }, 10);
        var rules = new List<StyleRule>
        {
            Element<Label>().Class(WGPanelStyle.Name)
                .Prop(Label.StylePropertyFont, Display(18))
                .Prop(Label.StylePropertyFontColor, Accent),
            Element<Label>().Class(WGPanelStyle.Heading)
                .Prop(Label.StylePropertyFont, Display(14))
                .Prop(Label.StylePropertyFontColor, Accent),
            Element<Label>().Class(WGPanelStyle.Mono)
                .Prop(Label.StylePropertyFont, PanelMono(11))
                .Prop(Label.StylePropertyFontColor, TextMuted),
            Element<Label>().Class(WGPanelStyle.MonoSmall)
                .Prop(Label.StylePropertyFont, PanelMono(10))
                .Prop(Label.StylePropertyFontColor, TextMuted),
            Element<Label>().Class(WGPanelStyle.Small)
                .Prop(Label.StylePropertyFont, small)
                .Prop(Label.StylePropertyFontColor, TextMuted),
            Element<RichTextLabel>().Class(WGPanelStyle.Small)
                .Prop(Label.StylePropertyFont, small)
                .Prop(Control.StylePropertyModulateSelf, TextMuted),
            Element<Label>().Class(WGPanelStyle.Tiny)
                .Prop(Label.StylePropertyFont, small),

            new StyleRule(new SelectorChild(
                    new SelectorElement(typeof(Button), new[] { WGPanelStyle.Filter }, null, null),
                    new SelectorElement(typeof(Label), null, null, null)),
                new[] { new StyleProperty(Label.StylePropertyFont, small) }),
        };

        foreach (var (name, color) in new[]
                 {
                     (WGPanelStyle.Text, Text),
                     (WGPanelStyle.Muted, TextMuted),
                     (WGPanelStyle.Accent, Accent),
                     (WGPanelStyle.Good, Good),
                     (WGPanelStyle.Caution, Caution),
                     (WGPanelStyle.Danger, Danger),
                     (WGPanelStyle.Off, TextDisabled),
                 })
        {
            rules.Add(Element<Label>().Class(name).Prop(Label.StylePropertyFontColor, color));
            rules.Add(Element<RichTextLabel>().Class(name).Prop(Control.StylePropertyModulateSelf, color));
        }

        foreach (var (name, box) in new[]
                 {
                     (WGPanelStyle.Ground, PanelFlat(Glass)),
                     (WGPanelStyle.Band, PanelFlat(GlassRaised, Edge, new Thickness(0, 0, 0, 1))),
                     (WGPanelStyle.Side, PanelFlat(GlassRaised)),
                     (WGPanelStyle.Well, PanelFlat(Ink)),
                     (WGPanelStyle.Status, PanelFlat(GlassRaised, Edge, new Thickness(0, 1, 0, 0))),
                     (WGPanelStyle.Frame, PanelFlat(Ink, EdgeSoft, new Thickness(1))),
                     (WGPanelStyle.Notice, PanelFlat(Color.Transparent, Caution, new Thickness(1), 9, 6)),
                     (WGPanelStyle.Chip, PanelFlat(GlassLight, EdgeSoft, new Thickness(1), 6, 1)),
                     (WGPanelStyle.Edge, PanelFlat(Edge)),
                     (WGPanelStyle.EdgeSoft, PanelFlat(EdgeSoft)),
                 })
        {
            rules.Add(Element<PanelContainer>().Class(name).Prop(PanelContainer.StylePropertyPanel, box));
        }

        // A button that asks first is a Button, whose box and tint these have to replace in every state.
        foreach (var pseudo in PlayerPanelPseudos)
        {
            var row = pseudo switch
            {
                ContainerButton.StylePseudoClassHover => GlassRaised,
                ContainerButton.StylePseudoClassPressed => GlassLight,
                _ => Color.Transparent,
            };
            var (fill, border) = pseudo switch
            {
                ContainerButton.StylePseudoClassHover => (ButtonHovered, EdgeLight),
                ContainerButton.StylePseudoClassPressed => (ButtonPressed, Accent),
                ContainerButton.StylePseudoClassDisabled => (ButtonDisabled, EdgeSoft),
                _ => (ButtonDefault, Edge),
            };
            // The skins' button texture tints its edge with the fill, which leaves a button on the page without a visible one.
            rules.Add(Element<ContainerButton>().Class(WGPanelStyle.Button).Pseudo(pseudo)
                .Prop(ContainerButton.StylePropertyStyleBox, PanelFlat(fill, border, new Thickness(1), 8, 2))
                .Prop(Control.StylePropertyModulateSelf, Color.White));
            rules.Add(Element<ContainerButton>().Class(WGPanelStyle.Button).Class(WGPanelStyle.Tight).Pseudo(pseudo)
                .Prop(ContainerButton.StylePropertyStyleBox, PanelFlat(fill, border, new Thickness(1), 4, 2)));
            rules.Add(Element<ContainerButton>().Class(WGPanelStyle.Filter).Pseudo(pseudo)
                .Prop(ContainerButton.StylePropertyStyleBox, PanelFlat(fill, border, new Thickness(1), 3, 1))
                .Prop(Control.StylePropertyModulateSelf, Color.White));

            var key = pseudo is ContainerButton.StylePseudoClassHover or ContainerButton.StylePseudoClassPressed ? GlassLight : Color.Transparent;
            rules.Add(Element<ContainerButton>().Class(WGPanelStyle.Row).Pseudo(pseudo)
                .Prop(ContainerButton.StylePropertyStyleBox, PanelFlat(row))
                .Prop(Control.StylePropertyModulateSelf, Color.White));
            rules.Add(Element<ContainerButton>().Class(WGPanelStyle.Key).Pseudo(pseudo)
                .Prop(ContainerButton.StylePropertyStyleBox, PanelFlat(key, across: 4, down: 4))
                .Prop(Control.StylePropertyModulateSelf, Color.White));
        }

        foreach (var (name, box) in new[]
                 {
                     (WGPanelStyle.RowLit, PanelFlat(GlassRaised)),
                     (WGPanelStyle.RowPicked, PanelFlat(Selection, Accent, new Thickness(1), 0, 0)),
                     (WGPanelStyle.RailOn, PanelFlat(GlassLight, Accent, new Thickness(WGPlayerPanelSizes.RailEdge, 0, 0, 0), 0, 0)),
                 })
        {
            foreach (var pseudo in PlayerPanelPseudos)
            {
                rules.Add(Element<ContainerButton>().Class(WGPanelStyle.Row).Class(name).Pseudo(pseudo)
                    .Prop(ContainerButton.StylePropertyStyleBox, box));
            }
        }

        return rules.ToArray();
    }

    private static StyleBoxFlat PanelFlat(Color fill, Color border = default, Thickness thickness = default, float? across = null, float? down = null)
    {
        var box = new StyleBoxFlat { BackgroundColor = fill, BorderColor = border, BorderThickness = thickness };
        if (across is { } horizontal)
            box.SetContentMarginOverride(StyleBox.Margin.Horizontal, horizontal);

        if (down is { } vertical)
            box.SetContentMarginOverride(StyleBox.Margin.Vertical, vertical);

        return box;
    }

    /// <summary>The upright weight of the mono face; the skins' own is bold, for readouts.</summary>
    private Font PanelMono(int size)
    {
        return _resCache.GetFont(new[] { "/Fonts/RobotoMono/RobotoMono-Regular.ttf", "/Fonts/NotoSans/NotoSans-Regular.ttf" }, size);
    }
}
