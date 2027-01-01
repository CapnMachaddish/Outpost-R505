using System.Linq;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// The style tags met while reading a text, and which of them own its characters: under several, a character takes the
/// innermost colour or rainbow and the innermost motion. Tags of different names may cross.
/// </summary>
internal sealed class WGStyleStretches
{
    private static readonly string[] ColorTags = { WGChatStyle.ColorTag, WGChatStyle.GradientTag, WGChatStyle.RainbowTag };
    private static readonly string[] MotionTags = { WGChatStyle.ShakeTag, WGChatStyle.WaveTag, WGChatStyle.ScrambleTag };

    private readonly List<Stretch> _stretches = new();

    /// <summary>The open tags of each name, so a text made of nothing but tags is read in one pass.</summary>
    private readonly Dictionary<string, Stack<int>> _open = new();

    /// <summary>A stretch of the words under one tag.</summary>
    private sealed class Stretch
    {
        public string Name = string.Empty;
        public int[] Colors = Array.Empty<int>();
        public int Start;
        public int End = -1;
    }

    /// <summary>The innermost open tag that colours and the one that moves, which own the characters read now; -1 for none.</summary>
    public (int Color, int Motion) Owner { get; private set; } = (-1, -1);

    public WGStyleStretches()
    {
        foreach (var name in ColorTags.Concat(MotionTags))
        {
            _open[name] = new Stack<int>();
        }
    }

    /// <summary>Opens a tag at a character. One that colours but has no colours of its own leaves them to something else.</summary>
    public void Open(string name, int[] colors, int at)
    {
        _open[name].Push(_stretches.Count);
        _stretches.Add(new Stretch { Name = name, Colors = colors, Start = at });
        Owner = (Innermost(ColorTags), Innermost(MotionTags));
    }

    /// <summary>Closes the innermost open tag of this name, if there is one.</summary>
    public void Close(string name, int at)
    {
        if (_open[name].TryPop(out var closed))
            _stretches[closed].End = at;

        Owner = (Innermost(ColorTags), Innermost(MotionTags));
    }

    /// <summary>The style of the character at <paramref name="index"/> of a text of <paramref name="length"/>, given its owner.</summary>
    public WGCharStyle Style((int Color, int Motion) owner, int index, int length)
    {
        var style = default(WGCharStyle);
        if (owner.Color >= 0)
        {
            var stretch = _stretches[owner.Color];
            var end = stretch.End < 0 ? length : stretch.End;
            if (stretch.Name == WGChatStyle.RainbowTag)
                style = style.WithRainbow();
            else if (stretch.Colors.Length > 0)
                style = style.WithColor(WGChatStyle.Blend(stretch.Colors, index - stretch.Start, end - stretch.Start));
        }

        return owner.Motion >= 0 ? style.WithMotion(WGChatStyle.MotionOf(_stretches[owner.Motion].Name)) : style;
    }

    /// <summary>The open tag of these names that was opened last.</summary>
    private int Innermost(string[] names)
    {
        var innermost = -1;
        foreach (var name in names)
        {
            if (_open[name].TryPeek(out var last))
                innermost = Math.Max(innermost, last);
        }

        return innermost;
    }
}
