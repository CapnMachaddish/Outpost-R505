using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Augments.UI;

/// <summary>A wheel of an augment's options, one sector each, with the one in use lit in the skin's accent.</summary>
public abstract class WGAugmentWheel : RadialMenu
{
    private readonly RadialContainer _main = new()
    {
        Name = "Main",
        HorizontalExpand = true,
        VerticalExpand = true,
        InitialRadius = 100,
        ReserveSpaceForHiddenChildren = false,
    };

    private readonly Color _accent =
        WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle)).Accent;

    /// <summary>Raised with the option the player picked.</summary>
    public event Action<int>? OnPicked;

    protected WGAugmentWheel()
    {
        BackButtonStyleClass = "RadialMenuBackButton";
        CloseButtonStyleClass = "RadialMenuCloseButton";
        HorizontalExpand = true;
        VerticalExpand = true;
        // Only how close to the screen's edge the wheel's center can open.
        MinSize = new Vector2(450, 450);
        AddChild(_main);
    }

    protected void AddOption(int option, string toolTip, bool inUse, Control icon)
    {
        var button = new RadialMenuTextureButtonWithSector
        {
            SetSize = new Vector2(64, 64),
            ToolTip = toolTip,
        };
        if (inUse)
        {
            button.DrawBorder = true;
            button.BorderColor = _accent;
            button.HoverBorderColor = _accent;
            button.BackgroundColor = _accent.WithAlpha(0.3f);
            button.HoverBackgroundColor = _accent.WithAlpha(0.45f);
        }

        icon.HorizontalAlignment = HAlignment.Center;
        icon.VerticalAlignment = VAlignment.Center;
        icon.MouseFilter = MouseFilterMode.Ignore;
        button.AddChild(icon);
        button.OnButtonUp += _ =>
        {
            OnPicked?.Invoke(option);
            Close();
        };
        _main.AddChild(button);
    }
}
