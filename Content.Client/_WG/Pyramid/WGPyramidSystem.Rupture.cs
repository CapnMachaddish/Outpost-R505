using System.Numerics;
using Content.Shared._WG.Pyramid;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Client._WG.Pyramid;

/// <summary>
/// The Pyramid's antimatter and its flickering. Each missile drags a trail of dark and violet flakes that fall inward
/// behind it; where one ends, space is unmade for a moment; and when the Pyramid stops being somewhere it leaves a
/// slit, an outline of itself and a tear to wherever it now is, and arrives as a line that opens.
/// </summary>
public sealed partial class WGPyramidSystem
{
    public readonly List<(MapId Map, Vector2 At, TimeSpan Opened, WGPyramidRupture Kind)> Ruptures = new();
    public readonly List<(MapId Map, Vector2 From, Vector2 To, TimeSpan When)> Flickers = new();

    private static readonly Color[] VoidPalette =
    {
        Color.FromHex("#b06cff"), Color.FromHex("#6a3fd0"), Color.FromHex("#f0e6ff"), Color.FromHex("#2a1650"),
        Color.FromHex("#ff7ad9"), Color.FromHex("#9fd3ff"),
    };

    /// <summary>How long its sprite takes to open out after a flicker, in seconds.</summary>
    private const float SettleSeconds = 0.45f;

    private float _trail;

    private void OnRupture(WGPyramidRuptureEvent ev)
    {
        var now = _timing.CurTime;
        Ruptures.Add((ev.Map, ev.At, now, ev.Kind));
        if (ev.Kind == WGPyramidRupture.Hull)
        {
            // Everything nearby is drawn in, and what comes back out is not the colour it went in.
            Converge(ev.Map, ev.At, 70, 5f, 13f);
            Scatter(ev.Map, ev.At, 50, 12f);
        }
        else
        {
            Scatter(ev.Map, ev.At, 36, 18f);
        }

        var eye = _eye.CurrentEye.Position;
        if (eye.MapId != ev.Map)
            return;

        var distance = Vector2.Distance(eye.Position, ev.At);
        if (distance < 45f)
            _warpOverlay.Start(now, (ev.Kind == WGPyramidRupture.Hull ? 0.9f : 0.5f) * (1f - distance / 45f));
    }

    private void OnFlicker(WGPyramidFlickerEvent ev)
    {
        var now = _timing.CurTime;
        Flickers.Add((ev.Map, ev.From, ev.To, now));
        Ruptures.Add((ev.Map, ev.From, now, WGPyramidRupture.Flicker));
        Ruptures.Add((ev.Map, ev.To, now, WGPyramidRupture.Flicker));
        if (TryGetEntity(ev.Pyramid, out var pyramid))
        {
            var state = StateOf(pyramid.Value);
            state.Flickered = now;
            state.Settling = true;
        }

        // What it shed where it was falls into the place it left; where it arrives, it sheds.
        Converge(ev.Map, ev.From, Still ? 50 : 160, 6f, 22f);
        Burst(ev.Map, ev.To, 220, 0.7f);

        var eye = _eye.CurrentEye.Position;
        if (eye.MapId != ev.Map)
            return;

        var distance = MathF.Min(Vector2.Distance(eye.Position, ev.From), Vector2.Distance(eye.Position, ev.To));
        if (distance >= 160f)
            return;

        var felt = 0.8f * (1f - distance / 160f);
        _warpOverlay.Start(now, felt);
        _song.Disturb(2f, Math.Clamp(felt, 0f, 1f));
    }

    /// <summary>After a flicker the Pyramid arrives as a tall bright line and opens out to its shape, stuttering.</summary>
    private void Settle(Entity<SpriteComponent?> ent, State state, TimeSpan now)
    {
        if (!state.Settling || state.CollapseStart != null)
            return;

        var u = (float) (now - state.Flickered).TotalSeconds / SettleSeconds;
        if (u >= 1f)
        {
            state.Settling = false;
            _sprite.SetScale(ent, new Vector2(4f, 4f));
            _sprite.SetOffset(ent, Vector2.Zero);
            _sprite.LayerSetColor(ent, "body", Color.White);
            _sprite.LayerSetColor(ent, "skin", Color.White);
            return;
        }

        var open = u * u;
        var jolt = Still ? 0f : (1f - u) * 0.8f;
        _sprite.SetScale(ent, new Vector2(4f * (0.04f + 0.96f * open), 4f * (1f + 0.7f * (1f - u))));
        _sprite.SetOffset(ent, new Vector2(_random.NextFloat(-jolt, jolt), 0f));
        var ghost = Color.White.WithAlpha(_random.Prob(0.5f * (1f - u)) ? 0.25f : 1f);
        _sprite.LayerSetColor(ent, "body", ghost);
        _sprite.LayerSetColor(ent, "skin", ghost);
    }

    /// <summary>Every missile on screen sheds its trail.</summary>
    private void UpdateMissiles(float frameTime)
    {
        _trail += frameTime * (Still ? 18f : 55f);
        var each = (int) _trail;
        _trail -= each;
        if (each == 0)
            return;

        // Roughly what is on screen, and a margin. Not the engine's own view box: for a frame as the view changes
        // hands (taking over a body) its corners come back the wrong way round, and it asserts.
        var eye = _eye.CurrentEye;
        var zoom = MathF.Max(1f, MathF.Max(MathF.Abs(eye.Zoom.X), MathF.Abs(eye.Zoom.Y)));
        var view = Box2.CenteredAround(eye.Position.Position, new Vector2(64f, 56f) * zoom);
        var map = eye.Position.MapId;
        var query = EntityQueryEnumerator<WGPyramidMissileVisualsComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID != map)
                continue;

            var at = _transform.GetWorldPosition(xform);
            if (!view.Contains(at))
                continue;

            for (var i = 0; i < each; i++)
            {
                var drift = _random.NextAngle().ToVec() * _random.NextFloat(0.2f, 1.6f);
                Add(Make(map, at + _random.NextVector2(0.35f), drift, _random.NextFloat(0.5f, 1.2f), _random.NextFloat(0.12f, 0.34f),
                    VoidPalette));
            }
        }
    }

    /// <summary>Flakes of the unmade colour thrown out from a point.</summary>
    private void Scatter(MapId map, Vector2 at, int count, float speed)
    {
        if (Still)
            count /= 2;

        for (var i = 0; i < count; i++)
        {
            var dir = _random.NextAngle().ToVec();
            Add(Make(map, at, dir * _random.NextFloat(speed * 0.25f, speed), _random.NextFloat(0.5f, 1.5f),
                _random.NextFloat(0.12f, 0.4f), VoidPalette));
        }
    }

    /// <summary>Flakes rushing in on a point from a ring round it, arriving together.</summary>
    private void Converge(MapId map, Vector2 at, int count, float near, float far)
    {
        for (var i = 0; i < count; i++)
        {
            var dir = _random.NextAngle().ToVec();
            var distance = _random.NextFloat(near, far);
            var speed = _random.NextFloat(18f, 34f);
            Add(Make(map, at + dir * distance, -dir * speed, distance / speed, _random.NextFloat(0.15f, 0.45f), VoidPalette));
        }
    }
}
