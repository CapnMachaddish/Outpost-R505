using System.Numerics;
using System.Text;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatFormatting;
using Robust.Client.Graphics;

namespace Content.Client._WG.ChatFormatting;

/// <summary>
/// Another font that draws each character in its own style, counting them as they come. It measures as the font inside it
/// does, so text wraps the same however its letters move. One is made for each time a tag is drawn.
/// </summary>
public sealed class WGStyleFont : Font
{
    private readonly Font _inner;
    private readonly WGDrawnStyles _styles;

    /// <summary>The colours of the markup being drawn, and how many there were when the styled words began.</summary>
    private readonly Stack<Color> _colors;
    private readonly int _depth;

    /// <summary>The time the letters have moved to, or null to hold them still.</summary>
    private readonly float? _time;

    /// <summary>The contrast colours too dark for the chat are lightened to, the moving rainbow's included; 1 for none.</summary>
    private readonly float _contrast;

    private int _at;

    public WGStyleFont(Font inner, WGDrawnStyles styles, Stack<Color> colors, float? time = null, float contrast = 1f)
    {
        _contrast = contrast;
        _inner = inner;
        _styles = styles;
        _colors = colors;
        _depth = colors.Count;
        _time = time;
    }

    public override int GetAscent(float scale) => _inner.GetAscent(scale);

    public override int GetHeight(float scale) => _inner.GetHeight(scale);

    public override int GetDescent(float scale) => _inner.GetDescent(scale);

    public override int GetLineHeight(float scale) => _inner.GetLineHeight(scale);

    public override CharMetrics? GetCharMetrics(Rune rune, float scale, bool fallback = true)
        => _inner.GetCharMetrics(rune, scale, fallback);

    public override float DrawChar(DrawingHandleBase handle, Rune rune, Vector2 baseline, float scale, Color color, bool fallback = true)
    {
        var next = Next(rune, color);
        var advance = _inner.DrawChar(handle, next.Rune, baseline + next.Offset * scale, scale, next.Color, fallback);
        // A letter standing in for another takes up the other's room, so the line doesn't jump.
        return next.Rune == rune ? advance : _inner.GetCharMetrics(rune, scale, fallback)?.Advance ?? advance;
    }

    public override float DrawCharOutline(DrawingHandleBase handle, Rune rune, Vector2 baseline, float scale, TextOutline outline, bool fallback = true)
        => _inner.DrawCharOutline(handle, rune, baseline, scale, outline, fallback);

    /// <summary>The rainbow's colour at a character and time, lightened as the still colours are.</summary>
    private Color Rainbow(int index, float time)
    {
        var color = WGTextMotion.Rainbow(index, time);
        return _contrast > 1f
            ? WGChatStyle.Unpack(WGChatContrast.Brighten(WGChatStyle.Pack(color), WGChatStyle.Pack(StyleNano.ChatBackgroundColor), _contrast))
            : color;
    }

    /// <summary>
    /// What to draw for the next character, given the colour the markup asks for. A colour tag opened inside the
    /// words by something else, such as a filter's highlight, wins until it closes. The line's opacity is kept, for the chat's fade.
    /// </summary>
    public (Rune Rune, Vector2 Offset, Color Color) Next(Rune rune, Color color)
    {
        var at = _at;
        // The styles are by UTF-16 character; a rune outside the basic plane takes two.
        _at += rune.Utf16SequenceLength;
        if (at >= _styles.Styles.Length)
            return (rune, Vector2.Zero, color);

        var style = _styles.Styles[at];
        if (_colors.Count <= _depth && _styles.Colors[at] is { } styled)
            color = (style.Rainbow && _time is { } turned ? Rainbow(at, turned) : styled).WithAlpha(color.A);

        if (_time is not { } time || style.Motion == WGMotion.None)
            return (rune, Vector2.Zero, color);

        return style.Motion == WGMotion.Scramble
            ? (WGTextMotion.Scramble(rune, at, time), Vector2.Zero, color)
            : (rune, WGTextMotion.Offset(style.Motion, at, time), color);
    }
}
