using Content.Client.Stylesheets;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.CCVar;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatFormatting;

/// <summary>
/// A tag's styles ready to draw: each character's style, and the colour it has while nothing moves, or null for one with
/// no colour of its own.
/// </summary>
public sealed record WGDrawnStyles(WGCharStyle[] Styles, Color?[] Colors);

/// <summary>
/// Draws the styling a player gave their words, as this client's settings allow. The settings are read as the text is
/// drawn, so changing one changes the lines already in the chat.
/// </summary>
public sealed partial class WGStyleTag : IMarkupTagHandler
{
    /// <summary>How many tags' styles are kept between frames.</summary>
    private const int CacheSize = 512;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<(string Runs, float Contrast, bool RadioVoice), WGDrawnStyles> _read = new();

    public string Name => WGChatStyleWire.TagName;

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        // Every push has its pop, so a tag that draws nothing pushes the font it found.
        var font = context.Font.Peek();
        var mode = (WGChatStyleMode) _cfg.GetCVar(WGChatStyleCVars.Shown);
        if (mode == WGChatStyleMode.Off || node.Value.StringValue is not { } runs)
        {
            context.Font.Push(font);
            return;
        }

        float? time = mode == WGChatStyleMode.ColorsOnly || _cfg.GetCVar(CCVars.ReducedMotion)
            ? null
            : (float) (_timing.RealTime.TotalSeconds % 3600);
        // Paper is light, so its colours are drawn as picked.
        var contrast = node.Attributes.ContainsKey(WGChatStyleWire.PaperAttribute)
            ? 1f
            : WGChatContrast.RatioFor(_cfg.GetCVar(WGChatStyleCVars.Brightness));
        var styles = Styles(runs, contrast, _cfg.GetCVar(WGChatStyleCVars.RadioVoice));
        context.Font.Push(new WGStyleFont(font, styles, context.Color, time, contrast));
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Pop();
    }

    private WGDrawnStyles Styles(string runs, float contrast, bool radioVoice)
    {
        if (_read.TryGetValue((runs, contrast, radioVoice), out var styles))
            return styles;

        if (_read.Count >= CacheSize)
            _read.Clear();

        styles = Read(runs, contrast, radioVoice);
        _read[(runs, contrast, radioVoice)] = styles;
        return styles;
    }

    /// <summary>
    /// A tag's styles and still colours, the dark ones lightened to <paramref name="contrast"/>. Voice colours on the radio
    /// are only there with <paramref name="radioVoice"/>.
    /// </summary>
    public static WGDrawnStyles Read(string runs, float contrast = 1f, bool radioVoice = false)
    {
        var background = WGChatStyle.Pack(StyleNano.ChatBackgroundColor);
        var styles = WGChatStyleWire.Decode(runs);
        var colors = new Color?[styles.Length];
        for (var i = 0; i < styles.Length; i++)
        {
            var still = WGChatStyle.Still(styles[i], i);
            if (still.HasColor && (radioVoice || !still.RadioVoice))
                colors[i] = WGChatStyle.Unpack(WGChatContrast.Brighten(still.Color, background, contrast));
        }

        return new WGDrawnStyles(styles, colors);
    }
}
