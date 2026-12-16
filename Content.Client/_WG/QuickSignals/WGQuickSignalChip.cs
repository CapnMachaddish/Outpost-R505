using System.Numerics;
using Content.Shared._WG.QuickSignals;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.QuickSignals;

/// <summary>
/// One quick signal notice: the signal with its glyph, who sent it and, for a locating signal, an arrow and the distance. It never
/// takes the mouse, so it can't eat a click meant for the world.
/// </summary>
public sealed class WGQuickSignalChip : PanelContainer
{
    private const float FadeTime = 0.6f;

    private readonly Label _count;
    private readonly BoxContainer? _bearing;
    private readonly WGQuickSignalArrow? _arrow;
    private readonly Label? _distance;
    private readonly float _duration;
    private float _elapsed;

    public string Signal { get; }

    /// <inheritdoc cref="WGQuickSignalEvent.Source"/>
    public int Source { get; }

    public string? Ship { get; }

    /// <summary>Whether it is labelled as for the sender's crew alone.</summary>
    public bool CrewOnly { get; }

    /// <summary>How many times this sender has repeated the signal while the notice was up.</summary>
    public int Count { get; private set; } = 1;

    public bool Located { get; }

    /// <summary>Where the sender was when the signal last went out.</summary>
    public Vector2 SenderPosition { get; private set; }

    /// <summary>The map that position is on.</summary>
    public NetEntity Map { get; private set; }

    public bool Expired => _elapsed >= _duration;

    public WGQuickSignalChip(WGQuickSignalEvent notice, WGQuickSignalPrototype signal)
    {
        Signal = signal.ID;
        Source = notice.Source;
        Ship = notice.Ship;
        CrewOnly = notice.CrewOnly;
        Located = notice.Located && !notice.Own; // the player needs no pointing to themself
        SenderPosition = notice.Position;
        Map = notice.Map;
        _duration = MathF.Max(signal.Duration, 1f);

        MouseFilter = MouseFilterMode.Ignore;
        MinWidth = 220;
        MaxWidth = 360;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.Black.WithAlpha(0.75f),
            BorderColor = signal.Color,
            BorderThickness = new Thickness(4, 0, 0, 0),
        };

        var title = new Label
        {
            Text = Loc.GetString(signal.Name).ToUpperInvariant(),
            FontColorOverride = signal.Color,
            StyleClasses = { "LabelHeading" },
        };
        _count = new Label { FontColorOverride = signal.Color, Visible = false };

        var heading = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        if (WGQuickSignalIcons.Glyph(signal, 16) is { } glyph)
            heading.AddChild(glyph);
        heading.AddChild(title);
        heading.AddChild(_count);

        var sender = notice.Ship == null
            ? notice.Sender
            : Loc.GetString("wg-quick-signal-from-ship", ("sender", notice.Sender), ("ship", notice.Ship));
        if (notice.CrewOnly)
            sender = Loc.GetString("wg-quick-signal-to-crew", ("sender", sender));

        // A rich label, as it wraps a long name.
        var from = new RichTextLabel { MouseFilter = MouseFilterMode.Ignore };
        from.SetMessage(FormattedMessage.FromUnformatted(sender));

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(10, 4, 8, 4),
        };
        body.AddChild(heading);
        body.AddChild(from);

        if (Located)
        {
            _arrow = new WGQuickSignalArrow
            {
                Color = signal.Color,
                MinSize = new Vector2(16, 16),
                VerticalAlignment = VAlignment.Center,
            };
            _distance = new Label();
            _bearing = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 6,
                Visible = false,
            };
            _bearing.AddChild(_arrow);
            _bearing.AddChild(_distance);
            body.AddChild(_bearing);
        }

        AddChild(body);
    }

    /// <summary>The same sender sent the same signal again: count it and start the notice's time over.</summary>
    public void Repeat(WGQuickSignalEvent notice)
    {
        Count++;
        _elapsed = 0f;
        SenderPosition = notice.Position;
        Map = notice.Map;
        _count.Text = Loc.GetString("wg-quick-signal-count", ("count", Count));
        _count.Visible = true;
    }

    /// <summary>Points the arrow along a direction on screen; null hides the bearing line.</summary>
    public void SetBearing(Vector2? direction, float distance)
    {
        if (_bearing == null || _arrow == null || _distance == null)
            return;

        _bearing.Visible = direction != null;
        if (direction is not { } along)
            return;

        _arrow.Heading = along;
        _distance.Text = Loc.GetString("wg-quick-signal-distance", ("distance", (int) MathF.Round(distance)));
    }

    /// <summary>Runs the notice's time and fades it out at the end.</summary>
    public void Tick(float frameTime)
    {
        _elapsed += frameTime;
        Modulate = Color.White.WithAlpha(Math.Clamp((_duration - _elapsed) / FadeTime, 0f, 1f));
    }
}
