using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.UserInterface.Controls;

/// <summary>
/// A button for something that can't be undone. The first press shakes it, turns it red and opens a popup under it
/// with <see cref="Warning"/>; a second press within <see cref="ResetTime"/> raises <see cref="OnConfirmed"/>. The
/// label never changes, so it stays short however long the warning is.
/// </summary>
public sealed partial class WGWarnButton : Button
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly Color ArmedColor = Color.FromHex("#8b2a24");
    private static readonly Color FlashColor = Color.FromHex("#d8503f");
    private const float ShakeSeconds = 0.3f;
    private const float FlashSeconds = 0.2f;
    private const float ShakePixels = 3f;

    private static readonly StyleBox.Margin[] Sides =
        { StyleBox.Margin.Left, StyleBox.Margin.Top, StyleBox.Margin.Right, StyleBox.Margin.Bottom };

    private readonly WGWarnPopup _popup = new();
    private readonly StyleBoxFlat _armedBox = new() { BorderColor = Color.FromHex("#c0443a"), BorderThickness = new Thickness(1) };
    private Thickness _restMargin;
    private TimeSpan? _armedAt;
    private uint _popupClosedFrame;
    private bool _holding;

    /// <summary>Raised by the second press, the one that confirms.</summary>
    public event Action<ButtonEventArgs>? OnConfirmed;

    /// <summary>What happens if the press is confirmed, as a sentence; shown in the popup.</summary>
    public string Warning { get; set; } = string.Empty;

    /// <summary>How long the button waits for the second press.</summary>
    public TimeSpan ResetTime { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>How long after the first press a second one is ignored, so a double click confirms nothing.</summary>
    public TimeSpan CooldownTime { get; set; } = TimeSpan.FromSeconds(0.4);

    /// <summary>Whether the first press has been made and the button is waiting for the second.</summary>
    public bool IsArmed => _armedAt != null;

    public WGWarnButton()
    {
        IoCManager.InjectDependencies(this);
        _popup.OnPopupHide += () =>
        {
            _popupClosedFrame = _timing.CurFrame;
            _popup.Orphan();
        };
        OnButtonDown += _ => _holding = true;
        OnButtonUp += _ => _holding = false;
        OnPressed += PressOrConfirm;
    }

    private void PressOrConfirm(ButtonEventArgs args)
    {
        if (_armedAt is not { } armedAt)
        {
            Arm();
            return;
        }

        if (_timing.RealTime - armedAt < CooldownTime)
            return;

        Disarm();
        OnConfirmed?.Invoke(args);
    }

    private void Arm()
    {
        _armedAt = _timing.RealTime;
        _restMargin = Margin;
        MatchStyleBox();
        StyleBoxOverride = _armedBox;
        Label.FontColorOverride = Color.White;

        // In the window the button is in, which may be one popped out of the game. It leaves the tree when it hides, so
        // that it doesn't keep a closed window in memory.
        if (Root is not { } root)
            return;

        root.ModalRoot.AddChild(_popup);
        _popup.SetText(Warning);
        _popup.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        var size = _popup.DesiredSize;
        var screen = root.Size;

        // Under the button, its right edge on the button's if it would run off the screen; above it if there is no
        // room below.
        var x = GlobalPosition.X + size.X > screen.X ? GlobalPosition.X + Size.X - size.X : GlobalPosition.X;
        var y = GlobalPosition.Y + Size.Y + size.Y + 2 > screen.Y ? GlobalPosition.Y - size.Y - 2 : GlobalPosition.Y + Size.Y + 2;
        _popup.Open(UIBox2.FromDimensions(new Vector2(Math.Max(0, x), Math.Max(0, y)), size));
    }

    /// <summary>
    /// Gives the armed box the padding and content margins of the style box the button would draw otherwise, so the
    /// label stays where it is.
    /// </summary>
    private void MatchStyleBox()
    {
        var rest = TryGetStyleProperty<StyleBox>(StylePropertyStyleBox, out var box)
            ? box
            : UserInterfaceManager.ThemeDefaults.ButtonStyle;

        foreach (var side in Sides)
        {
            var padding = rest.GetPadding(side);
            _armedBox.SetPadding(side, padding);
            _armedBox.SetContentMarginOverride(side, Math.Max(0, rest.GetContentMargin(side) - padding));
        }
    }

    /// <summary>Puts the button back as it was, without confirming.</summary>
    public void Disarm()
    {
        if (_armedAt == null)
            return;

        _armedAt = null;
        if (Margin != _restMargin)
            Margin = _restMargin;
        StyleBoxOverride = null;
        Label.FontColorOverride = null;
        if (_popup.Visible)
            _popup.Close();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_armedAt is not { } armedAt)
            return;

        // A click elsewhere closed the popup, the wait ran out, or the button was switched off or hidden. A click on
        // this button also closes the popup first, so a press in progress is left to confirm.
        var closedElsewhere = !_popup.Visible && !_holding && _timing.CurFrame > _popupClosedFrame;
        var elapsed = _timing.RealTime - armedAt;
        if (closedElsewhere || elapsed > ResetTime || Disabled || !VisibleInTree)
        {
            Disarm();
            return;
        }

        var t = (float) elapsed.TotalSeconds;
        _armedBox.BackgroundColor = t < FlashSeconds
            ? Color.InterpolateBetween(FlashColor, ArmedColor, t / FlashSeconds)
            : ArmedColor;

        // The margins move in step, left and right, so the button shakes without its neighbours moving.
        // Once the shake is over they are back at rest exactly, and left alone.
        var dx = t < ShakeSeconds ? MathF.Sin(t * MathF.Tau * 10) * ShakePixels * (1 - t / ShakeSeconds) : 0;
        var margin = new Thickness(_restMargin.Left + dx, _restMargin.Top, _restMargin.Right - dx, _restMargin.Bottom);
        if (margin != Margin)
            Margin = margin;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        Disarm();
    }
}

/// <summary>The popup under an armed <see cref="WGWarnButton"/>: the warning, then how to confirm.</summary>
public sealed class WGWarnPopup : Popup
{
    private readonly RichTextLabel _text = new() { Margin = new Thickness(10, 7) };

    public WGWarnPopup()
    {
        AddChild(new PanelContainer
        {
            MaxWidth = 300,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#2a1715"),
                BorderColor = Color.FromHex("#c0443a"),
                BorderThickness = new Thickness(1),
            },
            Children = { _text },
        });
    }

    public void SetText(string warning)
    {
        var message = new FormattedMessage();
        if (warning.Length > 0)
        {
            message.AddText(warning);
            message.PushNewline();
        }

        message.PushColor(Color.FromHex("#f4b8b0"));
        message.AddText(Loc.GetString("wg-warn-button-again"));
        message.Pop();
        _text.SetMessage(message, defaultColor: Color.FromHex("#f4d6d2"));
    }
}
