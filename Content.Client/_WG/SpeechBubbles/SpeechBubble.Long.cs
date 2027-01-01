using Content.Shared._WG.SpeechBubbles;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;

namespace Content.Client.Chat.UI;

public abstract partial class SpeechBubble
{
    /// <summary>The tallest a bubble shown whole gets before it scrolls: about eight lines.</summary>
    private const float WgFullMaxHeight = 136f;

    /// <summary>Messages up to this long keep the usual life; each further 50 characters adds a second.</summary>
    private const int WgLongFrom = 100;

    private Control? _wgScrolled;
    private float _wgOverflow;
    private float _wgLife;

    /// <summary>How long the bubble stays: longer for a long message, up to 10 s cut short or 15 s shown whole.</summary>
    private TimeSpan WgLifetime(ChatMessage message)
    {
        var full = IoCManager.Resolve<IConfigurationManager>().GetCVar(SpeechBubbleCVars.LongMode) == SpeechBubbleCVars.LongModeFull;
        var extra = Math.Max(0, message.Message.Length - WgLongFrom) / 50f;
        _wgLife = Math.Clamp((float) TotalTime.TotalSeconds + extra, (float) TotalTime.TotalSeconds, full ? 15f : 10f);
        return TimeSpan.FromSeconds(_wgLife);
    }

    /// <summary>When long bubbles show whole, caps a tall one's height; its text then scrolls over its life.</summary>
    private void WgFitLongBubble(Control bubble)
    {
        if (IoCManager.Resolve<IConfigurationManager>().GetCVar(SpeechBubbleCVars.LongMode) != SpeechBubbleCVars.LongModeFull ||
            ContentSize.Y <= WgFullMaxHeight)
            return;

        _wgOverflow = ContentSize.Y - WgFullMaxHeight;
        ContentSize = ContentSize with { Y = WgFullMaxHeight };
        _wgScrolled = bubble;
    }

    /// <summary>Moves a capped bubble's text up, holding the start a moment and reaching the end before it fades.</summary>
    private void WgScrollLongBubble(float timeLeft)
    {
        if (_wgScrolled == null)
            return;

        var elapsed = _wgLife - timeLeft;
        var progress = Math.Clamp((elapsed - 1f) / Math.Max(_wgLife - 2.5f, 1f), 0f, 1f);
        _wgScrolled.Margin = new Thickness(0, -_wgOverflow * progress, 0, 0);
    }
}
