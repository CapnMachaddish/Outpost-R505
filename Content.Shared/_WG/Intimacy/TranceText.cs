using Content.Shared._WG.ChatFormatting;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Intimacy;

/// <summary>How a trance's words look in chat: swaying, from violet to pink and back.</summary>
public static class TranceText
{
    public static readonly Color Violet = Color.FromHex("#b07cf0");
    public static readonly Color Pink = Color.FromHex("#ff9ad8");

    /// <summary>The colour of a letter some way between the two, which any number maps onto.</summary>
    public static Color At(float phase) =>
        Color.InterpolateBetween(Violet, Pink, 0.5f - 0.5f * MathF.Cos(phase * MathF.Tau));

    /// <summary>Plain text as styled markup. Players who turned chat styling off get it in one colour.</summary>
    public static string Markup(string text) => Markup(text, Violet, At);

    /// <summary>Text whose letters move, each in the colour for how far along it is.</summary>
    internal static string Markup(string text, Color plain, Func<float, Color> at)
    {
        var styles = new WGCharStyle[text.Length];
        for (var i = 0; i < styles.Length; i++)
        {
            var color = at((float) i / styles.Length);
            var rgb = color.RByte << 16 | color.GByte << 8 | color.BByte;
            styles[i] = WGCharStyle.Colored(rgb).WithMotion(WGMotion.Wave);
        }

        return $"[color={plain.ToHexNoAlpha()}][italic]{WGChatStyleWire.Open(styles)}{FormattedMessage.EscapeText(text)}{WGChatStyleWire.Close}[/italic][/color]";
    }
}
