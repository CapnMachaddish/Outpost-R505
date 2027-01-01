using System.Numerics;
using Content.Client._WG.Genitals;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Wolfmed.Gore;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Liquids;

/// <summary>Grid-relative arcs over the crew and fading specks below them. No droplet entities.</summary>
public sealed partial class WGSplashOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _time = default!;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprites;
    private static readonly ResPath WetArt = new("/Textures/_WG/Liquids/seabed.rsi");
    private readonly Queue<(EntityUid Grid, WGPlumeEvent Puff, TimeSpan Born)> _plumes = new();
    private const int Lobes = 13;
    private const int Sides = 10;
    private readonly DrawVertexUV2DColor[] _cloud = new DrawVertexUV2DColor[Lobes * Sides * 3];
    private static readonly Vector2[] Rim = MakeRim();

    /// <summary>Recent dispersal effects in grid space.</summary>
    public IEnumerable<(EntityUid Grid, WGPlumeEvent Puff, TimeSpan Born)> Plumes => _plumes;

    private Texture? _impact;
    private Texture? _drop;
    private readonly Queue<(EntityUid Parent, WolfmedSprayEvent Spray, SpriteSpecifier.Rsi Art, TimeSpan Born)> _blood = new();

    /// <summary>Visible sprays awaiting their landing, including their parent for grid-relative rendering.</summary>
    public IEnumerable<(EntityUid Parent, WolfmedSprayEvent Spray, SpriteSpecifier.Rsi Art, TimeSpan Born)> Blood => _blood;
    private readonly Queue<(EntityUid Grid, WGSplashEvent Spray, TimeSpan Born)> _bursts = new();
    private readonly Queue<(EntityUid Grid, Vector2 Position, Color Tint, TimeSpan Born, EntityUid? LocalSource)> _drops = new();

    /// <summary>Recent cosmetic drips, in grid coordinates.</summary>
    public IEnumerable<(EntityUid Grid, Vector2 Position, Color Tint, TimeSpan Born, EntityUid? LocalSource)> Drops => _drops;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV | OverlaySpace.WorldSpaceBelowEntities;

    public WGSplashOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _sprites = _entities.System<SpriteSystem>();
    }

    /// <summary>Keep a fixed upper bound on busy scenes.</summary>
    public void Add(EntityUid grid, WGSplashEvent spray)
    {
        if (_bursts.Count >= 64)
            _bursts.Dequeue();
        _bursts.Enqueue((grid, spray, _time.RealTime));
    }

    /// <summary>Play the existing Wolfmed animation without a temporary entity or sprite component.</summary>
    public void Add(EntityUid parent, WolfmedSprayEvent spray)
    {
        if (_blood.Count >= 64)
            _blood.Dequeue();
        var art = new SpriteSpecifier.Rsi(new ResPath("/Textures/_WG/Wolfmed/Effects/blood_splatter.rsi"), spray.State);
        _blood.Enqueue((parent, spray, art, _time.CurTime));
    }

    /// <summary>Expire even when no world viewport is drawing.</summary>
    public void ExpireBlood()
    {
        while (_blood.TryPeek(out var first) && _time.CurTime - first.Born >= TimeSpan.FromSeconds(first.Spray.Travel))
            _blood.Dequeue();
    }

    /// <summary>Cap simultaneous blooms independently of sprays and drips.</summary>
    public void Add(EntityUid grid, WGPlumeEvent puff)
    {
        if (_plumes.Count >= 32)
            _plumes.Dequeue();
        _plumes.Enqueue((grid, puff, _time.CurTime));
    }

    private static Vector2[] MakeRim()
    {
        var rim = new Vector2[Sides + 1];
        for (var i = 0; i < Sides; i++)
            rim[i] = new Vector2(MathF.Cos(MathF.Tau * i / Sides), MathF.Sin(MathF.Tau * i / Sides));
        rim[Sides] = rim[0];
        return rim;
    }

    private void DrawPlumes(in OverlayDrawArgs args)
    {
        while (_plumes.TryPeek(out var head) && (_time.CurTime - head.Born).TotalSeconds >= 5)
            _plumes.Dequeue();
        foreach (var (grid, puff, born) in _plumes)
        {
            if (!_entities.TryGetComponent<TransformComponent>(grid, out var xf) || xf.MapID != args.MapId)
                continue;
            var t = (float) (_time.CurTime - born).TotalSeconds / 5f;
            var pos = Vector2.Transform(puff.Origin + puff.Flow * (t * 1.9f), _transform.GetWorldMatrix(xf));
            if (!args.WorldAABB.Enlarged(2f).Contains(pos))
                continue;
            var spread = (0.12f + MathF.Sqrt(Math.Max(0f, t)) * 0.95f) * puff.Strength;
            // Fade each lobe out to its rim and submit the entire cloud together.
            var tint = Color.FromSrgb(puff.Tint).WithAlpha(0.34f * (1f - t) * (1f - t));
            var clear = tint.WithAlpha(0f);
            var count = 0;
            for (var i = 0; i < Lobes; i++)
            {
                var phase = i * 2.4f + t * (i % 3 - 1);
                var delta = new Vector2(MathF.Cos(phase), MathF.Sin(phase)) * (spread * i / 12f);
                var radius = spread * (0.84f - i * 0.04f);
                var center = pos + delta;
                var edge = new DrawVertexUV2DColor(center + Rim[0] * radius, clear);
                for (var j = 1; j <= Sides; j++)
                {
                    _cloud[count++] = new DrawVertexUV2DColor(center, tint);
                    _cloud[count++] = edge;
                    edge = new DrawVertexUV2DColor(center + Rim[j] * radius, clear);
                    _cloud[count++] = edge;
                }
            }
            args.WorldHandle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, _cloud);
        }
    }

    private void DrawBlood(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        foreach (var (parent, spray, art, born) in _blood)
        {
            var elapsed = _time.CurTime - born;
            if (elapsed < TimeSpan.Zero || elapsed.TotalSeconds >= spray.Travel ||
                !_entities.TryGetComponent<TransformComponent>(parent, out var xf) || xf.MapID != args.MapId)
                continue;

            var origin = Vector2.Transform(spray.Origin, _transform.GetWorldMatrix(xf));
            if (!args.WorldAABB.Enlarged(4f).Contains(origin))
                continue;
            var t = (float) elapsed.TotalSeconds / spray.Travel;
            var rotation = _transform.GetWorldRotation(xf);
            var angle = rotation + new Angle(spray.Angle);
            // The eleven artwork frames span 1.1 s. Play the full sequence over the flight.
            var position = origin + angle.ToVec() * (t * (1.45f - 0.45f * t) * spray.Distance);
            position.Y += 0.48f * t * (1f - t);
            var frame = _sprites.GetFrame(art, TimeSpan.FromSeconds(1.1 * t), false);
            var size = new Vector2(frame.Width, frame.Height) / 32f * Math.Clamp(0.45f + 0.15f * spray.Distance, 0.45f, 0.9f);
            var color = spray.Color.WithAlpha(0.9f * (1f - t * t * t));
            handle.DrawTextureRect(frame, new Box2Rotated(Box2.CenteredAround(position, size), angle, position), color);
            if (spray.Return != Vector2.Zero && t < 0.48f)
                Flecks(handle, origin, rotation.RotateVec(spray.Return), spray.Color, t / 0.48f);
            if (spray.Slash)
            {
                Flecks(handle, origin, (angle + Angle.FromDegrees(32)).ToVec() * spray.Wings.Y, spray.Color, t);
                Flecks(handle, origin, (angle - Angle.FromDegrees(32)).ToVec() * spray.Wings.X, spray.Color, t);
            }
        }
    }

    private static void Flecks(DrawingHandleWorld handle, Vector2 origin, Vector2 vector, Color color, float t)
    {
        if (vector.LengthSquared() < 0.01f)
            return;
        for (var i = 0; i < 5; i++)
        {
            var offset = new Vector2(-vector.Y, vector.X) * (0.12f * MathF.Sin(i * 4f));
            var position = origin + (vector * (1f - 0.09f * i) + offset) * t;
            position.Y += (1f - t) * (0.14f + t * 0.6f);
            handle.DrawRect(Box2.CenteredAround(position, new Vector2((i == 1 ? 2f : 1f) / 32f)), color.WithAlpha(0.8f * (1f - t * t)));
        }
    }

    /// <summary>The mark is cosmetic. A stain cannot supply more reagent to the floor.</summary>
    public void Drip(EntityUid grid, Vector2 position, Color tint, TimeSpan born, EntityUid? localSource = null)
    {
        if (_drops.Count >= 128)
            _drops.Dequeue();
        _drops.Enqueue((grid, position, tint, born, localSource));
    }

    /// <summary>Remove a viewer-only mark's pending drops when authorization expires.</summary>
    internal void ForgetDrips(EntityUid source)
    {
        for (var i = _drops.Count; i > 0; i--)
        {
            var drop = _drops.Dequeue();
            if (drop.LocalSource != source)
                _drops.Enqueue(drop);
        }
    }

    private void DrawDrops(in OverlayDrawArgs args, bool floor)
    {
        if (_drops.Count == 0)
            return;

        var now = _time.CurTime;
        while (_drops.TryPeek(out var first) && (now - first.Born).TotalSeconds >= 6)
            _drops.Dequeue();

        var up = (-(args.Viewport.Eye?.Rotation ?? Angle.Zero)).RotateVec(Vector2.UnitY);
        var plain = _entities.System<GenitalsVisualizerSystem>().PlainView;
        foreach (var (grid, point, tint, born, localSource) in _drops)
        {
            if (plain && localSource != null)
                continue;

            var age = (float) (now - born).TotalSeconds;
            if (age < 0 || floor != (age >= 0.38f) || age >= 6 ||
                !_entities.TryGetComponent<TransformComponent>(grid, out var xf) || xf.MapID != args.MapId)
                continue;

            var position = Vector2.Transform(point, _transform.GetWorldMatrix(xf));
            if (!args.WorldAABB.Enlarged(1f).Contains(position))
                continue;
            if (floor)
            {
                _impact ??= _sprites.Frame0(new SpriteSpecifier.Rsi(WetArt, "impact"));
                args.WorldHandle.DrawTextureRect(_impact, Box2.CenteredAround(position, Vector2.One),
                    tint.WithAlpha(0.65f * (1f - age / 6f)));
                continue;
            }

            var t = age / 0.38f;
            position += up * (0.36f * (1f - t * t));
            _drop ??= _sprites.Frame0(new SpriteSpecifier.Rsi(WetArt, "drop"));
            args.WorldHandle.DrawTextureRect(_drop, new Box2Rotated(Box2.CenteredAround(position, Vector2.One),
                -(args.Viewport.Eye?.Rotation ?? Angle.Zero), position), tint.WithAlpha(0.95f));
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var now = _time.RealTime;
        var floor = args.Space == OverlaySpace.WorldSpaceBelowEntities;
        DrawDrops(args, floor);
        if (!floor)
        {
            DrawPlumes(args);
            DrawBlood(args);
        }
        while (_bursts.TryPeek(out var first) && (now - first.Born).TotalSeconds > 12)
            _bursts.Dequeue();

        foreach (var (grid, spray, born) in _bursts)
        {
            var age = (float) (now - born).TotalSeconds;
            if (age > (floor && spray.Mist ? 12f : 0.6f) ||
                !_entities.TryGetComponent<TransformComponent>(grid, out var xform) || xform.MapID != args.MapId)
                continue;
            var matrix = _transform.GetWorldMatrix(grid);
            var origin = Vector2.Transform(spray.Origin, matrix);
            if (!args.WorldAABB.Enlarged(7f).Contains(origin))
                continue;
            var count = spray.Ends.Length == 1 ? 18 : 6;
            for (var ray = 0; ray < spray.Ends.Length; ray++)
            {
                var delta = Vector2.Transform(spray.Ends[ray], matrix) - origin;
                for (var i = 0; i < count; i++)
                {
                    var n = ray * count + i;
                    var progress = age / (0.32f + 0.04f * (n % 5));
                    if (floor != (progress >= 1f))
                        continue;
                    var t = Math.Min(1f, progress);
                    var lateral = new Vector2(MathF.Sin(n * 4.1f), MathF.Cos(n * 2.4f)) * (0.05f + 0.025f * (n % 4));
                    var point = origin + (delta * (0.4f + 0.6f * (i + 1) / count) + lateral) * t;
                    point.Y += (1f - t) * (0.22f + t * (spray.Mist ? 0.5f : 1.5f));
                    var size = (n % 3 == 0 ? 2f : 1f) / 32f;
                    var alpha = floor ? 0.5f * (1f - age / (spray.Mist ? 12f : 0.6f)) : 0.9f;
                    var color = Color.InterpolateBetween(spray.Tint, Color.White, n % 4 == 0 ? 0.42f : 0.04f);
                    args.WorldHandle.DrawRect(Box2.CenteredAround(point, new Vector2(size)), color.WithAlpha(alpha));
                }
            }
        }
    }
}
