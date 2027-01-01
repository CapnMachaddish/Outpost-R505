using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>One line of text cut to its width that scrolls across while its row is hovered when it is too long to fit.</summary>
public sealed class WGMarqueeLabel : Control
{
    /// <summary>Scroll speed while hovered, in UI units per second.</summary>
    private const float Speed = 36f;

    /// <summary>Seconds held at each end before turning back.</summary>
    private const float Hold = 0.9f;

    /// <summary>Speed of the slide home once the pointer leaves.</summary>
    private const float ReturnSpeed = 260f;

    private readonly Label _label;
    private bool _hovered;
    private float _offset;
    private float _held;
    private int _direction = 1;

    /// <summary>The button the text sits in, whose hover sets it scrolling.</summary>
    public BaseButton? Row { get; set; }

    /// <summary>How far the text has scrolled, in UI units.</summary>
    public float Offset => _offset;

    /// <summary>The text shown; setting it scrolls back to the start.</summary>
    public string? Text
    {
        get => _label.Text;
        set
        {
            _label.Text = value;
            _offset = 0;
            InvalidateMeasure();
        }
    }

    /// <summary>The text's colour, when not the style's.</summary>
    public Color? FontColorOverride
    {
        get => _label.FontColorOverride;
        set => _label.FontColorOverride = value;
    }

    /// <summary>A clipped label that leaves the pointer to its row.</summary>
    public WGMarqueeLabel()
    {
        RectClipContent = true;
        HorizontalExpand = true;
        // Taking the pointer would keep the row from lighting up and sounding under it.
        MouseFilter = MouseFilterMode.Ignore;
        _label = new Label { MouseFilter = MouseFilterMode.Ignore };
        AddChild(_label);
    }

    /// <summary>How far the text runs past the visible width, in UI units.</summary>
    private float Overflow => MathF.Max(0, _label.DesiredSize.X - Size.X);

    /// <summary>Asks for no width at all, so it takes only what its neighbours leave; the text is clipped to that.</summary>
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _label.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
        return new Vector2(0, _label.DesiredSize.Y);
    }

    /// <summary>Places the text at its full width, shifted left by the scroll.</summary>
    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _label.Arrange(UIBox2.FromDimensions(new Vector2(-_offset, 0), new Vector2(_label.DesiredSize.X, finalSize.Y)));
        return finalSize;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Advance(args.DeltaSeconds, Row?.IsHovered ?? false);
    }

    /// <summary>Scrolls from the moment it is hovered, holding at each end, and slides home once the pointer leaves.</summary>
    public void Advance(float seconds, bool hovered)
    {
        if (hovered && !_hovered)
        {
            _held = Hold;
            _direction = 1;
        }

        _hovered = hovered;
        var overflow = Overflow;
        var before = _offset;

        if (!_hovered || overflow <= 0)
        {
            _offset = MathF.Max(0, _offset - ReturnSpeed * seconds);
        }
        else if (_held < Hold)
        {
            _held += seconds;
        }
        else
        {
            _offset += _direction * Speed * seconds;
            if (_offset >= overflow || _offset <= 0)
            {
                _offset = Math.Clamp(_offset, 0, overflow);
                _direction = -_direction;
                _held = 0;
            }
        }

        if (!MathHelper.CloseTo(before, _offset))
            InvalidateArrange();
    }
}
