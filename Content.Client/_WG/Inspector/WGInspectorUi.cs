using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.PlayerPanel;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Inspector;

/// <summary>The small controls the Inspector's windows are made of.</summary>
public static class WGInspectorUi
{
    private const int IconSize = 10;

    /// <summary>The player's skin, for colours that carry a state.</summary>
    public static WolfgateSkin Skin => WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));

    public static BoxContainer Row(params Control[] children)
    {
        return Box(BoxContainer.LayoutOrientation.Horizontal, children);
    }

    public static BoxContainer Column(params Control[] children)
    {
        return Box(BoxContainer.LayoutOrientation.Vertical, children);
    }

    private static BoxContainer Box(BoxContainer.LayoutOrientation orientation, Control[] children)
    {
        var box = new BoxContainer { Orientation = orientation, SeparationOverride = 4, HorizontalExpand = true };
        foreach (var child in children)
        {
            box.AddChild(child);
        }

        return box;
    }

    /// <summary>A small button with an icon in place of a label, and a tooltip that says what it does.</summary>
    public static Button Icon(string icon, string tooltip, Action? pressed = null)
    {
        var button = new Button();
        MakeIcon(button, icon, tooltip);
        if (pressed != null)
            button.OnPressed += _ => pressed();

        return button;
    }

    /// <summary>Like <see cref="Icon"/>, for what can't be undone.</summary>
    public static WGWarnButton WarnIcon(string icon, string tooltip, string warning, Action confirmed)
    {
        var button = new WGWarnButton { Warning = warning };
        MakeIcon(button, icon, tooltip);
        button.OnConfirmed += _ => confirmed();
        return button;
    }

    private static void MakeIcon(Button button, string icon, string tooltip)
    {
        WGFontAwesome.SetIcon(button.Label, icon, IconSize);
        button.MinSize = new Vector2(26, 26);
        button.VerticalAlignment = Control.VAlignment.Center;
        button.ToolTip = tooltip;
        WGPanelToolTip.Use(button, false);
    }

    /// <summary>A button with a label, and an icon in front of it if it has one.</summary>
    public static Button Text(string label, Action pressed, string? icon = null)
    {
        return WGPlayerPanelParts.Button(label, null, _ => pressed(), icon);
    }

    /// <summary>
    /// A line of text that ends in an ellipsis where its room does. What is cut is in its tooltip, unless it stands on a
    /// button, which has to feel the pointer and carry the tooltip itself.
    /// </summary>
    public static WGPanelLabel Line(string text, string? style = null, bool onButton = false)
    {
        var label = new WGPanelLabel { ClipText = true, HorizontalExpand = true, VerticalAlignment = Control.VAlignment.Center };
        if (style != null)
            label.StyleClasses.Add(style);

        if (onButton)
        {
            label.Text = text;
            return label;
        }

        label.MouseFilter = Control.MouseFilterMode.Pass;
        WGPanelToolTip.Use(label, false);
        Say(label, text);
        return label;
    }

    /// <summary>Changes a line's text, and its tooltip with it.</summary>
    public static void Say(Label line, string text, string? tooltip = null)
    {
        line.Text = text;
        line.ToolTip = tooltip ?? text;
    }

    /// <summary>A section's heading.</summary>
    public static Label Heading(string text)
    {
        return new WGPanelLabel { Text = text, StyleClasses = { "LabelHeading" }, Margin = new Thickness(0, 6, 0, 0), ClipText = true };
    }

    /// <summary>Fills a window, on a ground that doesn't let the game through as the skins' windows do.</summary>
    public static void Fill(FancyWindow window, Control content)
    {
        content.Margin = new Thickness(8);
        window.ContentsContainer.AddChild(new PanelContainer { StyleClasses = { WGPanelStyle.Ground }, Children = { content } });
    }
}

/// <summary>Text that wraps to its room and is never read as markup.</summary>
public sealed class WGInspectorNote : RichTextLabel
{
    private string _text = string.Empty;

    public WGInspectorNote()
    {
        HorizontalExpand = true;
        Visible = false;
    }

    /// <summary>What it says now.</summary>
    public string Shown => _text;

    /// <summary>Shows a text in a colour; nothing takes no room.</summary>
    public void Say(string text, Color color)
    {
        _text = text;
        Visible = text.Length > 0;
        SetMessage(text, color);
    }
}
