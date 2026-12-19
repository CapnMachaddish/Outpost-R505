using System.Numerics;
using Content.Shared._WG.TitleScreen;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>The lobby title's spectrum rule: drifting colours, a soft bloom and the effects in <see cref="WGNeonEffect"/>.</summary>
/// <remarks>
/// Drawn from the skin's rule texture and faded in from both ends, after Aphelion's neon rail. Three effects come at
/// random, a pulse answers the pointer coming onto the title and a charge answers Join Round. The SSymphony panel sets how
/// it behaves and can set any effect off. It holds still, and plays nothing, under reduced motion. A skin whose rule is
/// clear draws nothing.
/// </remarks>
public sealed partial class WGNeonRule : PanelContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Share of the width over which each end fades in.</summary>
    private const float EndFade = 0.08f;

    /// <summary>Vertical slices the rule is drawn in, so the end fades, highlights and the wrap stay smooth.</summary>
    private const int Slices = 64;


    /// <summary>Bloom layers: how far each reaches past the tube, in UI units, and how strongly it shows.</summary>
    private static readonly (float Reach, float Alpha)[] Bloom = { (2f, 0.28f), (5f, 0.12f), (9f, 0.05f) };

    private static readonly Color Highlight = Color.FromHex("#fff6e2");
    private static readonly WGNeonSettings Defaults = new();

    private WGTitleScreenSystem? _system;
    private float _phase;

    /// <summary>The quad a span is drawn with, reused: stackalloc fails the client sandbox.</summary>
    private readonly DrawVertexUV2D[] _span = new DrawVertexUV2D[4];
    private float _pulseAt = 0.5f;

    /// <summary>Seconds a coloured light runs, and how far along the rule it gets, as a share of the width.</summary>
    private const float GlintSeconds = 0.9f;
    private const float GlintReach = 0.9f;

    /// <summary>Coloured lights running out from a point, with the seconds each has run.</summary>
    private readonly List<(float At, Color Colour, float Ran)> _glints = new();
    private bool _pointerOver;

    /// <summary>Effects playing now, with the seconds each has run.</summary>
    private readonly Dictionary<WGNeonEffect, float> _playing = new();

    /// <summary>Seconds until each random effect next plays.</summary>
    private readonly Dictionary<WGNeonEffect, float> _waits = new();

    /// <summary>A rule that lets the pointer through to what is under it.</summary>
    public WGNeonRule()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
    }

    private WGNeonSettings Settings => _system?.NeonSettings ?? Defaults;

    private bool ReducedMotion => _cfg.GetCVar(CCVars.ReducedMotion);

    /// <summary>Plays an effect now, enabled or not, unless the player has reduced motion on.</summary>
    public void Play(WGNeonEffect effect)
    {
        if (!ReducedMotion)
            _playing[effect] = 0f;
    }

    /// <summary>Plays an effect now if the panel has it enabled.</summary>
    public void PlayIfEnabled(WGNeonEffect effect)
    {
        if (Settings.Enabled.Contains(effect))
            Play(effect);
    }

    /// <summary>Runs a light out both ways from a point on the screen, as when something lands on the rule.</summary>
    public void Glint(float globalPixelX, Color colour)
    {
        if (!ReducedMotion && PixelSize.X > 0)
            _glints.Add((Math.Clamp((globalPixelX - GlobalPixelPosition.X) / PixelSize.X, 0f, 1f), colour, 0f));
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system = _systems.GetEntitySystem<WGTitleScreenSystem>();
        _system.NeonTriggered += Play;
        _waits.Clear();
        // The tube catches as the lobby opens.
        PlayIfEnabled(WGNeonEffect.Stutter);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
            _system.NeonTriggered -= Play;
        _playing.Clear();
    }

    /// <summary>Moves the drift, runs the effects playing, starts random ones when due and watches the pointer.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!VisibleInTree)
            return;

        var settings = Settings;
        var dt = args.DeltaSeconds;
        var reduced = ReducedMotion;

        // The colours run forward along the texture and back along its mirror, so the loop has no seam.
        if (settings.Drift && !reduced && settings.DriftSeconds > 0)
            _phase = (_phase + dt / settings.DriftSeconds) % 2f;

        foreach (var effect in WGNeonTimings.All)
        {
            if (!_playing.TryGetValue(effect, out var ran))
                continue;

            // A charge races the colours a set distance on top of the drift, quickest at the press.
            if (effect == WGNeonEffect.Charge && !reduced)
            {
                var duration = WGNeonTimings.Duration(effect);
                _phase = (_phase + WGNeonTimings.ChargeTravel(ran / duration, (ran + dt) / duration)) % 2f;
            }

            ran += dt;
            if (ran >= WGNeonTimings.Duration(effect))
                _playing.Remove(effect);
            else
                _playing[effect] = ran;
        }

        for (var i = _glints.Count - 1; i >= 0; i--)
        {
            var (at, colour, ran) = _glints[i];
            if (reduced || ran + dt >= GlintSeconds)
                _glints.RemoveAt(i);
            else
                _glints[i] = (at, colour, ran + dt);
        }

        if (reduced)
        {
            _playing.Clear();
            return;
        }

        // Waits are kept in seconds at rate 1 and run down at the current rate, so a rate change applies to waits under way.
        var rate = WGNeonTimings.RateScale(settings.RandomRate);
        foreach (var effect in WGNeonTimings.All)
        {
            if (!settings.Enabled.Contains(effect) || rate <= 0
                || WGNeonTimings.NextWait(effect, 1f, _random.NextFloat()) is not { } wait)
            {
                _waits.Remove(effect);
                continue;
            }

            if (!_waits.TryGetValue(effect, out var left))
            {
                _waits[effect] = wait;
                continue;
            }

            left -= dt * rate;
            if (left > 0)
            {
                _waits[effect] = left;
                continue;
            }

            Play(effect);
            _waits[effect] = wait;
        }

        WatchPointer();
    }

    /// <summary>A pulse from under the pointer when it comes onto the title block, unless a window is in the way.</summary>
    private void WatchPointer()
    {
        if (Parent is not { } area || Width <= 0)
            return;

        var mouse = UserInterfaceManager.MousePositionScaled.Position;
        var over = UIBox2.FromDimensions(area.GlobalPosition, area.Size).Contains(mouse) && !UnderWindow();
        if (over && !_pointerOver)
        {
            _pulseAt = Math.Clamp((mouse.X - GlobalPosition.X) / Width, 0f, 1f);
            PlayIfEnabled(WGNeonEffect.Pulse);
        }

        _pointerOver = over;
    }

    private bool UnderWindow()
    {
        for (var control = UserInterfaceManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control is BaseWindow)
                return true;
        }

        return false;
    }

    /// <summary>How far through an effect is, from 0 to 1, or -1 when it isn't playing.</summary>
    private float Progress(WGNeonEffect effect)
    {
        return _playing.TryGetValue(effect, out var ran) ? ran / WGNeonTimings.Duration(effect) : -1f;
    }

    /// <summary>Draws the bloom, the tube and whichever effects are playing.</summary>
    protected override void Draw(DrawingHandleScreen handle)
    {
        if (GetStyleBox() is not StyleBoxTexture { Texture: { } texture })
        {
            base.Draw(handle);
            return;
        }

        var settings = Settings;
        var box = PixelSizeBox;
        var stutter = Progress(WGNeonEffect.Stutter);
        var brightness = stutter >= 0 ? WGNeonTimings.StutterBrightness(stutter) : 1f;
        var charge = WGNeonTimings.ChargeStrength(Progress(WGNeonEffect.Charge));

        if (settings.Glow)
        {
            foreach (var (reach, alpha) in Bloom)
            {
                var grow = reach * UIScale;
                DrawTube(handle, texture, new UIBox2(box.Left, box.Top - grow, box.Right, box.Bottom + grow),
                    MathF.Min(1f, alpha * brightness * (1f + 1.5f * charge)));
            }
        }

        DrawTube(handle, texture, box, brightness);

        var sweep = Progress(WGNeonEffect.Sweep);
        if (sweep >= 0)
            DrawSweep(handle, box, WGNeonTimings.SweepCentre(sweep), brightness);

        var pulse = Progress(WGNeonEffect.Pulse);
        if (pulse >= 0)
            DrawPulse(handle, box, pulse, brightness);

        foreach (var (at, colour, ran) in _glints)
            DrawFronts(handle, box, at, ran / GlintSeconds * GlintReach, (1f - ran / GlintSeconds) * brightness, colour);

        var ticks = Progress(WGNeonEffect.Ticks);
        if (ticks >= 0)
            DrawTicks(handle, box, WGNeonTimings.TicksStrength(ticks) * brightness);
    }

    /// <summary>The texture's colours across <paramref name="rect"/>, shifted by the phase and faded at both ends.</summary>
    /// <remarks>
    /// The drift runs over two lengths of the texture: forward, then mirrored, so the colours turn back the way they came
    /// instead of jumping from the last colour to the first.
    /// </remarks>
    private void DrawTube(DrawingHandleScreen handle, Texture texture, UIBox2 rect, float alpha)
    {
        for (var i = 0; i < Slices; i++)
        {
            var from = (float) i / Slices;
            var to = (float) (i + 1) / Slices;
            var shown = alpha * Fade((from + to) / 2f);
            if (shown <= 0.001f)
                continue;

            var left = rect.Left + rect.Width * from;
            var right = rect.Left + rect.Width * to;
            var modulate = Color.White.WithAlpha(shown);
            var start = (from + _phase) % 2f;
            var end = start + (to - from);
            var at = start;
            var x = left;

            // A slice can cross the turn at 1 or the wrap at 2: draw each part on its own.
            while (end - at > 0.00001f)
            {
                var stop = MathF.Min(end, at < 1f ? 1f : 2f);
                var xStop = left + (right - left) * ((stop - start) / (end - start));
                DrawSpan(handle, texture, new UIBox2(x, rect.Top, xStop, rect.Bottom), at % 2f, stop - (at >= 2f ? 2f : 0f), modulate);
                x = xStop;
                at = stop;
                if (at >= 2f)
                {
                    at -= 2f;
                    end -= 2f;
                    start -= 2f;
                }
            }
        }
    }

    /// <summary>Draws the texture between positions <paramref name="from"/> and <paramref name="to"/>; past 1 it reads mirrored.</summary>
    /// <remarks>
    /// Drawn as a textured quad with explicit coordinates, so a mirrored span samples right to left within itself too and
    /// neighbouring slices meet without a step.
    /// </remarks>
    private void DrawSpan(DrawingHandleScreen handle, Texture texture, UIBox2 rect, float from, float to, Color modulate)
    {
        // Spans are split at 1, so a span starting below 1 ends at or below it.
        var u0 = from < 1f ? from : 2f - from;
        var u1 = from < 1f ? to : 2f - to;
        // Textures are stored flipped, so the top edge samples V = 1, as Clyde's own screen quads do.
        _span[0] = new DrawVertexUV2D(rect.TopLeft, new Vector2(u0, 1f));
        _span[1] = new DrawVertexUV2D(rect.BottomLeft, new Vector2(u0, 0f));
        _span[2] = new DrawVertexUV2D(rect.TopRight, new Vector2(u1, 1f));
        _span[3] = new DrawVertexUV2D(rect.BottomRight, new Vector2(u1, 0f));
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, texture, _span, modulate);
    }

    /// <summary>A cream highlight centred at <paramref name="centre"/>, a share of the width.</summary>
    private void DrawSweep(DrawingHandleScreen handle, UIBox2 box, float centre, float brightness)
    {
        const float halfWidth = 0.08f;
        DrawGlint(handle, box, x =>
        {
            var d = MathF.Abs(x - centre) / halfWidth;
            return d >= 1f ? 0f : (1f - d) * (1f - d) * 0.9f * brightness;
        });
    }

    /// <summary>Two bright fronts running out both ways from where the pointer came on.</summary>
    private void DrawPulse(DrawingHandleScreen handle, UIBox2 box, float t, float brightness)
    {
        DrawFronts(handle, box, _pulseAt, MathF.Max(_pulseAt, 1f - _pulseAt) * t, (1f - t) * 0.9f * brightness, Highlight);
    }

    /// <summary>Two bright fronts <paramref name="reach"/> either side of a point.</summary>
    private void DrawFronts(DrawingHandleScreen handle, UIBox2 box, float from, float reach, float strength, Color colour)
    {
        const float halfWidth = 0.05f;
        DrawGlint(handle, box, x =>
        {
            var d = MathF.Min(MathF.Abs(x - (from - reach)), MathF.Abs(x - (from + reach))) / halfWidth;
            return d >= 1f ? 0f : (1f - d) * strength;
        }, colour);
    }

    /// <summary>A highlight over the tube, its strength at each point along it given by <paramref name="strength"/>.</summary>
    private void DrawGlint(DrawingHandleScreen handle, UIBox2 box, Func<float, float> strength, Color? colour = null)
    {
        var light = colour ?? Highlight;
        var spill = 2f * UIScale;
        for (var i = 0; i < Slices; i++)
        {
            var from = (float) i / Slices;
            var to = (float) (i + 1) / Slices;
            var alpha = strength((from + to) / 2f) * Fade((from + to) / 2f);
            if (alpha <= 0.001f)
                continue;
            handle.DrawRect(new UIBox2(box.Left + box.Width * from, box.Top - spill, box.Left + box.Width * to, box.Bottom + spill),
                light.WithAlpha(alpha));
        }
    }

    /// <summary>Fine registration ticks above and below the tube, clear of both ends.</summary>
    private void DrawTicks(DrawingHandleScreen handle, UIBox2 box, float strength)
    {
        if (strength <= 0.001f)
            return;
        var step = 22f * UIScale;
        var width = MathF.Max(1f, UIScale);
        var gap = 2f * UIScale;
        var length = 5f * UIScale;
        var colour = Highlight.WithAlpha(0.8f * strength);
        for (var x = box.Left + box.Width * EndFade; x <= box.Right - box.Width * EndFade; x += step)
        {
            handle.DrawRect(new UIBox2(x, box.Top - gap - length, x + width, box.Top - gap), colour);
            handle.DrawRect(new UIBox2(x, box.Bottom + gap, x + width, box.Bottom + gap + length), colour);
        }
    }

    private static float Fade(float x)
    {
        return Math.Clamp(MathF.Min(x, 1f - x) / EndFade, 0f, 1f);
    }
}
