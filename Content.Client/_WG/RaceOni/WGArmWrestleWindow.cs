using System.Numerics;
using Content.Shared._WG.RaceOni.Challenge;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceOni;

/// <summary>The arm wrestling game: hold the button to raise your grip and keep it in the band.</summary>
public sealed class WGArmWrestleWindow : DefaultWindow
{
    private readonly WGArmWrestleGauge _gauge;
    private readonly Label _note = new() { HorizontalAlignment = HAlignment.Center };

    /// <summary>The player began or stopped pushing.</summary>
    public event Action<bool>? Pushed;

    public WGArmWrestleWindow(IGameTiming timing)
    {
        Title = Loc.GetString("wg-oni-challenge-window");
        SetSize = new Vector2(300, 380);
        Resizable = false;

        _gauge = new WGArmWrestleGauge(timing) { VerticalExpand = true, HorizontalExpand = true };
        _gauge.Pushed += pushing => Pushed?.Invoke(pushing);
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
        box.AddChild(new Label { Text = Loc.GetString("wg-oni-challenge-window-help"), HorizontalAlignment = HAlignment.Center });
        box.AddChild(_gauge);
        box.AddChild(_note);
        Contents.AddChild(box);
    }

    /// <summary>Shows how the game stands for the player and for the other one.</summary>
    public void Show(WGArmWrestlingComponent own, WGArmWrestlingComponent? other)
    {
        _gauge.Own = own;
        _gauge.Other = other;
        _note.Text = Loc.GetString("wg-oni-challenge-window-score", ("own", $"{own.Score:0.0}"), ("other", $"{other?.Score ?? 0f:0.0}"));
    }
}

/// <summary>A tall gauge with the band, the player's grip and, fainter, the other one's.</summary>
public sealed class WGArmWrestleGauge : Control
{
    private static readonly Color Back = Color.FromHex("#1b1e26");
    private static readonly Color BandColor = Color.FromHex("#4f8f5a");
    private static readonly Color Held = Color.FromHex("#f2c14e");
    private static readonly Color Lost = Color.FromHex("#d8dde6");
    private static readonly Color Theirs = Color.FromHex("#c0605a");

    private readonly IGameTiming _timing;
    private bool _pushing;

    public WGArmWrestlingComponent? Own;
    public WGArmWrestlingComponent? Other;

    public event Action<bool>? Pushed;

    public WGArmWrestleGauge(IGameTiming timing)
    {
        _timing = timing;
        MouseFilter = MouseFilterMode.Stop;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        args.Handle();
        SetPushing(true);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            SetPushing(false);
    }

    private void SetPushing(bool pushing)
    {
        if (_pushing == pushing)
            return;

        _pushing = pushing;
        Pushed?.Invoke(pushing);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = PixelSizeBox;
        handle.DrawRect(box, Back);
        if (Own is not { } own)
            return;

        var seconds = MathF.Max(0f, (float) (_timing.CurTime - own.Start).TotalSeconds);
        var band = WGArmWrestlingSystem.Band(seconds, own.Phase);
        var half = WGArmWrestlingSystem.HalfBand;
        handle.DrawRect(new UIBox2(box.Left, At(box, band + half), box.Right, At(box, band - half)), BandColor);
        if (Other is { } other)
            Mark(handle, box, other.Grip, 0.25f, Theirs);

        Mark(handle, box, own.Grip, 0.6f, MathF.Abs(own.Grip - band) <= half ? Held : Lost);
    }

    private static float At(UIBox2 box, float height)
    {
        return box.Bottom - Math.Clamp(height, 0f, 1f) * box.Height;
    }

    private void Mark(DrawingHandleScreen handle, UIBox2 box, float height, float width, Color color)
    {
        var y = At(box, height);
        var inset = box.Width * (1f - width) / 2f;
        handle.DrawRect(new UIBox2(box.Left + inset, y - 4f * UIScale, box.Right - inset, y + 4f * UIScale), color);
    }
}
