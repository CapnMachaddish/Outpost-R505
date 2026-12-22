using System.Linq;
using Content.Client._WG.ChatTextSize;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatTextSize;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

// The chat log's text size and line spacing; see Content.Client/_WG/ChatTextSize.
public partial class ChatBox
{
    private const string WgTextSizeClass = "WGChatTextSize";

    /// <summary>The smallest chat text size a nonzero setting gives.</summary>
    public const int MinTextSize = 8;

    private int _wgTextSize;
    private int _wgLineSpacing;
    private Stylesheet? _wgBaseSheet;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        WgUpdateTextSize();
    }

    /// <summary>
    /// Gives the log its own copy of the theme with one more font rule when the player's size or spacing differs from
    /// the theme, and rebuilds it when the setting or the theme changes.
    /// </summary>
    private void WgUpdateTextSize()
    {
        var size = _cfg.GetCVar(ChatTextSizeCVars.Size);
        var spacing = _cfg.GetCVar(ChatTextSizeCVars.LineSpacing);
        var sheet = UserInterfaceManager.Stylesheet;
        if (size == _wgTextSize && spacing == _wgLineSpacing && sheet == _wgBaseSheet)
            return;

        var resized = size != _wgTextSize;
        _wgTextSize = size;
        _wgLineSpacing = spacing;
        _wgBaseSheet = sheet;

        WgApplyLogFont(sheet, size, spacing);

        // Sizes written into a line are scaled as it is added.
        if (resized)
            Repopulate();
    }

    /// <summary>
    /// Scales the font sizes a line's own markup asks for, as speech and radio do, so the player's size applies to what
    /// is said and not only to the names. Whispers stay smaller and shouts larger than plain speech.
    /// </summary>
    private void WgScaleTextSize(FormattedMessage message)
    {
        var size = _cfg.GetCVar(ChatTextSizeCVars.Size);
        if (size <= 0)
            return;

        size = Math.Max(size, MinTextSize);
        foreach (var node in message.Nodes)
        {
            if (node.Name != "font" || !node.Attributes.TryGetValue("size", out var written) || written.LongValue is not { } points)
                continue;

            var scaled = (long) MathF.Round((float) points * size / FontTag.DefaultSize);
            node.Attributes["size"] = new MarkupParameter(LongValue: Math.Max(scaled, MinTextSize));
        }
    }

    private void WgApplyLogFont(Stylesheet? sheet, int size, int spacing)
    {
        Contents.Stylesheet = null;
        if (sheet == null || size <= 0 && spacing <= 0)
            return;

        Font font;
        if (size > 0)
        {
            font = IoCManager.Resolve<IResourceCache>().NotoStack(size: Math.Max(size, MinTextSize));
        }
        else
        {
            Contents.ForceRunStyleUpdate();
            font = Contents.TryGetStyleProperty<Font>("font", out var themed)
                ? themed
                : UserInterfaceManager.ThemeDefaults.DefaultFont;
        }

        if (spacing > 0)
            font = new WGSpacedFont(font, spacing);

        Contents.AddStyleClass(WgTextSizeClass);
        var rule = new StyleRule(
            new SelectorElement(typeof(OutputPanel), new[] { WgTextSizeClass }, null, null),
            new[] { new StyleProperty("font", font) });
        Contents.Stylesheet = new Stylesheet(sheet.Rules.Append(rule).ToList());
    }
}
