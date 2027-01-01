using System.Linq;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.RoundSetup;

/// <summary>A scroll container whose bar fades out while the mouse is away and the list is still.</summary>
public sealed class WGFadingScrollContainer : ScrollContainer
{
    /// <summary>Seconds the bar stays after the last scroll or hover.</summary>
    public const float Linger = 1f;

    /// <summary>Fade speed, in opacity per second.</summary>
    public const float FadeSpeed = 4f;

    private VScrollBar? _bar;
    private float _idle = Linger;
    private float _alpha;
    private float _lastValue;

    public WGFadingScrollContainer()
    {
        HScrollEnabled = false;
        _bar = Children.OfType<VScrollBar>().FirstOrDefault();
        if (_bar != null)
            _bar.Modulate = Color.Transparent;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_bar == null)
            return;

        var value = _bar.Value;
        if (Hovered() || MathF.Abs(value - _lastValue) > 0.01f)
            _idle = 0;
        else
            _idle += args.DeltaSeconds;

        _lastValue = value;
        var target = _idle < Linger ? 1f : 0f;
        _alpha = target > _alpha
            ? MathF.Min(target, _alpha + FadeSpeed * args.DeltaSeconds)
            : MathF.Max(target, _alpha - FadeSpeed * args.DeltaSeconds);
        _bar.Modulate = Color.White.WithAlpha(_alpha);
    }

    /// <summary>Whether the mouse is over this container or anything in it, or is dragging its bar.</summary>
    private bool Hovered()
    {
        if (UserInterfaceManager.ControlFocused == _bar)
            return true;

        for (var control = UserInterfaceManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control == this)
                return true;
        }

        return false;
    }
}
