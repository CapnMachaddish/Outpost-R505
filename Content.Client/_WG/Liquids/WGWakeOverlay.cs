using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Liquids;

/// <summary>Short-lived expanding ripples. All positions are local to the client.</summary>
public sealed partial class WGWakeOverlay : Overlay
{
    [Dependency] private IGameTiming _time = default!;

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IEntityManager _entities = default!;
    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _glow;
    private readonly record struct Ripple(MapId Map, Vector2 Position, float Size, float Glow, TimeSpan Born, EntityUid? Grid, Color Tint, EntityUid? Sinking = null);
    private readonly Dictionary<EntityUid, TimeSpan> _descents = new();
    private readonly Queue<Ripple> _rings = new();
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

    public WGWakeOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _glow = _prototypes.Index(SpriteSystem.UnshadedId).Instance();
        ZIndex = 13;
    }

    /// <summary>Keep memory bounded even in a crowd.</summary>
    public void Add(MapId map, Vector2 position, float size, float glow) =>
        Enqueue(new Ripple(map, position, size, glow, _time.RealTime, null, new Color(0.78f, 0.96f, 1f, 0.6f)));

    /// <summary>A single grid-relative cue drives the impact above and the ring underneath the sprite.</summary>
    public void Impact(MapId map, EntityUid grid, Vector2 local, float size, Color tint, EntityUid? sinking = null)
    {
        var now = _time.RealTime;
        Enqueue(new Ripple(map, local, size, 0f, now, grid, tint, sinking));
        if (sinking is { } uid)
            _descents[uid] = now;
    }

    /// <summary>Match a projected object to its recent impact without a second sprite.</summary>
    public float Descending(EntityUid uid) => _descents.TryGetValue(uid, out var start)
        ? Math.Clamp(1f - (float) (_time.RealTime - start).TotalSeconds / 0.55f, 0f, 1f)
        : 0f;

    private void Expire()
    {
        var ring = _rings.Dequeue();
        if (ring.Sinking is { } uid && _descents.GetValueOrDefault(uid) == ring.Born)
            _descents.Remove(uid);
    }

    private void Enqueue(Ripple pulse)
    {
        if (_rings.Count >= 128)
            Expire();
        _rings.Enqueue(pulse);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var now = _time.RealTime;
        while (_rings.TryPeek(out var first) && (now - first.Born).TotalSeconds >= 0.9)
            Expire();

        foreach (var ring in _rings)
        {
            var age = (float) (now - ring.Born).TotalSeconds / 0.9f;
            var spray = args.Space == OverlaySpace.WorldSpaceBelowFOV;
            if (ring.Map != args.MapId || spray && (ring.Grid == null || age >= 0.5f))
                continue;
            var position = ring.Position;
            if (ring.Grid is { } grid)
            {
                if (!_entities.TryGetComponent<TransformComponent>(grid, out var xf) || xf.MapID != args.MapId)
                    continue;
                position = Vector2.Transform(position, _transform.GetWorldMatrix(xf));
            }
            if (!args.WorldAABB.Enlarged(ring.Size).Contains(position))
                continue;
            if (spray)
            {
                Spray(args, ring, position, age * 2f);
                continue;
            }

            var radius = ring.Size * (0.25f + 0.75f * age);
            var tint = ring.Grid != null
                ? Color.InterpolateBetween(ring.Tint, Color.White, 0.54f).WithAlpha(0.74f)
                : Color.InterpolateBetween(ring.Tint, new Color(0.12f, 1f, 0.92f, 1f), ring.Glow);
            tint = tint.WithAlpha(tint.A * (1f - age));
            if (ring.Glow > 0f)
                args.WorldHandle.UseShader(_glow);
            var phase = ring.Position.X * 5f + ring.Position.Y * 7f;
            for (var i = 0; i < 9; i++)
            {
                var angle = phase + i * 2.4f;
                var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var point = position + dir * (radius * (0.78f + i % 3 * 0.11f));
                var size = (0.026f + 0.013f * (i % 3)) * (1f - 0.55f * age);
                if (ring.Glow > 0f)
                    args.WorldHandle.DrawCircle(point, size * 2.8f,
                        new Color(0f, 0.68f, 1f, 0.28f * ring.Glow * (1f - age)));
                args.WorldHandle.DrawRect(Box2.CenteredAround(point, new Vector2(size * 2f)), tint);
            }
            if (ring.Glow > 0f)
                args.WorldHandle.UseShader(null);
        }
    }

    private static void Spray(in OverlayDrawArgs args, Ripple ring, Vector2 origin, float age)
    {
        var up = (-(args.Viewport.Eye?.Rotation ?? Angle.Zero)).RotateVec(Vector2.UnitY);
        var count = 4 + (int) (ring.Size * 12f);
        var phase = ring.Position.X * 5f + ring.Position.Y * 7f;
        for (var i = 0; i < count; i++)
        {
            var t = age / (0.68f + 0.08f * (i % 5));
            if (t >= 1f)
                continue;
            var angle = phase + i * 2.4f;
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var arc = 4f * t * (1f - t) * (0.35f + 0.15f * (i % 3));
            var point = origin + ring.Size * (dir * (0.14f + 0.67f * t) + up * arc);
            var tint = Color.InterpolateBetween(ring.Tint, Color.White, i % 3 == 0 ? 0.55f : 0.12f);
            var size = new Vector2(1f, i % 2 + 1f) / 32f;
            args.WorldHandle.DrawRect(Box2.CenteredAround(point, size), tint.WithAlpha(1f - t * t));
        }
    }
}
