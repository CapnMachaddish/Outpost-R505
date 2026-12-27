using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Billiards.UI;

/// <summary>The panels of the billiards window, built in code since StyleNano has no hook for module styles.</summary>
public static class BilliardsStyles
{
    private static readonly Color Background = Color.FromHex("#25252A");
    private static readonly Color BackgroundDark = Color.FromHex("#1B1B1E");
    private static readonly Color Border = Color.FromHex("#3B3E56");

    public static readonly StyleBoxFlat Plate = Box(Background, Border, 1, 6, 6);
    public static readonly StyleBoxFlat PlateActive = Box(Background, StyleNano.GoodGreenFore, 2, 6, 6);
    public static readonly StyleBoxFlat Portrait = Box(BackgroundDark, Border, 1, 2, 2);
    public static readonly StyleBoxFlat Callout = Box(BackgroundDark, StyleNano.NanoGold, 2, 24, 10);
    public static readonly StyleBoxFlat Life = Box(StyleNano.DangerousRedFore, StyleNano.ButtonColorCautionDefault, 1, 0, 0);
    public static readonly StyleBoxFlat LifeLost = Box(BackgroundDark, Border, 1, 0, 0);
    public static readonly StyleBoxFlat Menu = Box(Background, StyleNano.NanoGold, 2, 16, 12);

    private static StyleBoxFlat Box(Color fill, Color border, float thickness, float horizontal, float vertical)
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = fill,
            BorderColor = border,
            BorderThickness = new Thickness(thickness),
        };
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, horizontal);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, vertical);
        return box;
    }
}
