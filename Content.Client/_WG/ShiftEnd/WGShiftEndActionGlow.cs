using System.Numerics;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.ShiftEnd;

/// <summary>
/// Drawn over the shift-end action's button: a gold border that pulses, and a band of light that sweeps across it.
/// Draws nothing once the button holds another action, until <see cref="WGShiftEndActionGlowSystem"/> takes it off.
/// </summary>
public sealed partial class WGShiftEndActionGlow : Control
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly Color Gold = Color.FromHex("#ffcc44");

    /// <summary>Seconds per pulse of the border, and per sweep of the shimmer.</summary>
    private const float PulsePeriod = 1.6f;
    private const float SweepPeriod = 2.4f;

    private readonly WGShiftEndActionGlowSystem _system;
    private readonly ActionButton _button;
    private readonly Vector2[] _quad = new Vector2[4];

    public WGShiftEndActionGlow(WGShiftEndActionGlowSystem system, ActionButton button)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _button = button;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (!_system.IsPanelAction(_button.ActionId))
            return;

        var time = (float) _timing.RealTime.TotalSeconds;
        var size = PixelSize;
        var box = PixelSizeBox;

        // The border breathes between faint and bright.
        var pulse = 0.5f + 0.5f * MathF.Sin(time * MathF.Tau / PulsePeriod);
        var border = Gold.WithAlpha(0.35f + 0.5f * pulse);
        var width = Math.Max(2f, 3f * UIScale);
        for (var i = 0; i < (int) width; i++)
        {
            handle.DrawRect(new UIBox2(box.Left + i, box.Top + i, box.Right - i, box.Bottom - i), border, false);
        }

        // A slanted band of light crosses the button, then rests before the next pass.
        var sweep = time % SweepPeriod / SweepPeriod * 2f;
        if (sweep > 1f)
            return;

        var band = size.X * 0.25f;
        var slant = size.Y * 0.5f;
        var x = -band - slant + sweep * (size.X + band + slant * 2f);
        var shine = Color.White.WithAlpha(0.35f * MathF.Sin(sweep * MathF.PI));
        // A reused array: the client sandbox refuses stackalloc.
        _quad[0] = new Vector2(x + slant, 0);
        _quad[1] = new Vector2(x + slant + band, 0);
        _quad[2] = new Vector2(x + band, size.Y);
        _quad[3] = new Vector2(x, size.Y);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _quad, shine);
    }
}
