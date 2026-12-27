using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.QuickSignals;

/// <summary>The one notice a busy channel's routine signals fold into: how many there have been.</summary>
public sealed class WGQuickSignalBusyChip : PanelContainer
{
    private const float Duration = 6f;
    private const float FadeTime = 0.6f;

    private readonly Label _label;
    private float _elapsed;

    /// <summary>Signals folded in since it went up.</summary>
    public int Count { get; private set; }

    public bool Expired => _elapsed >= Duration;

    public WGQuickSignalBusyChip(Color color)
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinWidth = 220;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.Black.WithAlpha(0.75f),
            BorderColor = color,
            BorderThickness = new Thickness(4, 0, 0, 0),
        };

        _label = new Label { Margin = new Thickness(10, 4, 8, 4), FontColorOverride = color };
        AddChild(_label);
    }

    /// <summary>Folds one more signal in and starts the notice's time over.</summary>
    public void Add()
    {
        Count++;
        _elapsed = 0f;
        _label.Text = Loc.GetString("wg-quick-signal-busy", ("count", Count));
    }

    /// <summary>Runs the notice's time and fades it out at the end.</summary>
    public void Tick(float frameTime)
    {
        _elapsed += frameTime;
        Modulate = Color.White.WithAlpha(Math.Clamp((Duration - _elapsed) / FadeTime, 0f, 1f));
    }
}
