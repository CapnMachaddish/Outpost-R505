using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// How an entry of a <see cref="WGIconOptionButton"/> looks: its tooltip, the row's tint, its icons and their tint, and
/// the colour of its label.
/// </summary>
public sealed record WGOptionLook(
    string? ToolTip,
    Color? RowColor = null,
    Control[]? Icons = null,
    Color? IconColor = null,
    Color? LabelColor = null);

/// <summary>
/// An option button whose entries look like the rows of the chat's channel list: icons before the label, the channel's
/// colours and a tooltip. The engine's option button builds each entry's button itself, so the look is handed over
/// for the one <see cref="OptionButton.AddItem(string, int?)"/> call and put on in <see cref="ButtonOverride"/>.
/// </summary>
public sealed class WGIconOptionButton : OptionButton
{
    private WGOptionLook? _next;

    /// <summary>Cuts the picked entry's label to the room there is, instead of taking that room from what stands beside it.</summary>
    public void ClipLabel()
    {
        foreach (var part in GetChild(0).Children)
        {
            if (part is Label label)
                label.ClipText = true;
        }
    }

    /// <summary>Adds an entry with <paramref name="look"/>.</summary>
    public void AddItem(string label, int id, WGOptionLook look)
    {
        _next = look;
        try
        {
            AddItem(label, id);
        }
        finally
        {
            _next = null;
        }
    }

    public override void ButtonOverride(Button button)
    {
        base.ButtonOverride(button);

        if (_next is not { } look)
            return;

        button.ToolTip = look.ToolTip;
        if (look.RowColor is { } row)
            button.Modulate = row;

        if (look.LabelColor is { } text)
            button.Label.FontColorOverride = text;

        if (look.Icons is not { Length: > 0 } icons)
            return;

        var label = button.Label;
        button.RemoveChild(label);
        label.HorizontalExpand = true;

        var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        for (var i = 0; i < icons.Length; i++)
        {
            var icon = icons[i];
            icon.Margin = new Thickness(0, 0, i == icons.Length - 1 ? 6 : 2, 0);
            if (look.IconColor is { } tint)
                icon.Modulate = tint;

            line.AddChild(icon);
        }

        line.AddChild(label);
        button.AddChild(line);
    }
}

/// <summary>
/// A crossed-out sign, a ring with a slash, drawn at the size of the chat's icons; put before a ghost it reads "no
/// ghosts", as an AGS is hidden from them.
/// </summary>
public sealed class WGCrossOutGlyph : Control
{
    /// <summary>The stroke's width, in virtual pixels.</summary>
    private const float Stroke = 1.5f;

    public WGCrossOutGlyph()
    {
        MinSize = new Vector2(16, 16);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var center = new Vector2(PixelSize.X, PixelSize.Y) / 2f;
        var radius = MathF.Min(PixelSize.X, PixelSize.Y) / 2f - UIScale;
        var stroke = Stroke * UIScale;
        if (radius <= stroke)
            return;

        // The engine draws one-pixel outlines and lines, so the stroke is laid down a half pixel at a time.
        for (var r = radius - stroke; r <= radius; r += 0.5f)
        {
            handle.DrawCircle(center, r, Color.White, filled: false);
        }

        var reach = (radius - stroke / 2) * MathF.Sqrt(0.5f);
        for (var offset = -stroke / 2; offset <= stroke / 2; offset += 0.5f)
        {
            var shift = new Vector2(offset, -offset) * MathF.Sqrt(0.5f);
            handle.DrawLine(center + new Vector2(-reach, -reach) + shift, center + new Vector2(reach, reach) + shift, Color.White);
        }
    }
}
