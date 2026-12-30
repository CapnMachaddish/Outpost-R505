using System.Numerics;
using Content.Shared._WG.Lattice;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Lattice.Wrath;

/// <summary>Drawing helpers for the Lattice's effects.</summary>
internal static class WGLatticeDraw
{
    public static void Line(DrawingHandleWorld handle, Vector2 from, Vector2 to, float width, Color colour)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 0.01f || width <= 0f)
            return;

        var middle = (from + to) / 2f;
        var box = Box2.CenteredAround(middle, new Vector2(length, width));
        handle.DrawRect(new Box2Rotated(box, new Angle(MathF.Atan2(delta.Y, delta.X)), middle), colour);
    }

    /// <summary>A closed polygon of a number of sides round a point.</summary>
    public static void Polygon(DrawingHandleWorld handle, Vector2 centre, float radius, int sides, float turn, float width, Color colour)
    {
        var last = centre + new Angle(turn).ToVec() * radius;
        for (var i = 1; i <= sides; i++)
        {
            var next = centre + new Angle(turn + i * MathF.Tau / sides).ToVec() * radius;
            Line(handle, last, next, width, colour);
            last = next;
        }
    }

    /// <summary>The anchor glyph from the status display: a ring round a pulsing core with a breathing halo.</summary>
    public static void AnchorGlyph(DrawingHandleWorld handle, Vector2 centre, float radius, float glow, float width, Color colour)
    {
        Polygon(handle, centre, radius, 40, 0f, width, colour);
        handle.DrawCircle(centre, radius * (0.35f + 0.15f * glow), colour.WithAlpha(colour.A * (0.6f + 0.4f * glow)));
        Polygon(handle, centre, radius * (1.4f + 0.3f * glow), 40, 0f, width * 0.6f, colour.WithAlpha(colour.A * 0.25f * (1f - glow)));
    }
}

/// <summary>Draws the Lattice's lances, tethers, marks, spirals, shockwaves and motes.</summary>
public sealed partial class WGLatticeWrathOverlay : Overlay
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> LanceShader = "WGLatticeLance";
    private const int TetherSteps = 48;

    private readonly WGLatticeWrathSystem _system;
    private readonly ShaderInstance _lance;
    private DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[96];
    private int _count;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGLatticeWrathOverlay(WGLatticeWrathSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        ZIndex = 187;
        _lance = _proto.Index(LanceShader).InstanceUnique();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var time = (float) _timing.RealTime.TotalSeconds;
        var still = _system.Still;
        DrawRings(handle, args.MapId, now);
        DrawLances(handle, args.MapId, now);
        DrawSpirals(handle, args.MapId, now, time, still);
        DrawTethers(handle, args.MapId, now, time, still);
        DrawMotes(handle, args.MapId, args.WorldAABB.Enlarged(4f));
    }

    #region Lances

    private void DrawLances(DrawingHandleWorld handle, MapId map, TimeSpan now)
    {
        _count = 0;
        foreach (var lance in _system.Lances)
        {
            if (lance.Event.Map != map)
                continue;

            var fade = 1f - (float) (now - lance.Fired).TotalSeconds / WGLatticeWrathSystem.LanceLife(lance.Event.Kind);
            if (fade <= 0f)
                continue;

            var (width, kind) = lance.Event.Kind switch
            {
                WGLatticeLance.Hymn => (26f, 1f),
                WGLatticeLance.Lash => (5f, 2f),
                _ => (8f, 0f),
            };

            foreach (var to in lance.Event.To)
                AddQuad(lance.Event.From, to, width, fade, kind, lance.Seed);
        }

        foreach (var (rift, when) in _system.Rifts)
        {
            if (rift.Map != map)
                continue;

            var fade = 1f - (float) (now - when).TotalSeconds / WGLatticeWrathMath.RiftSeconds;
            if (fade > 0f)
                AddQuad(rift.From, rift.To, 14f, fade, 3f, rift.From.X * 0.013f);
        }

        if (_count == 0)
            return;

        handle.UseShader(_lance);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, _vertices.AsSpan(0, _count));
        handle.UseShader(null);
    }

    /// <summary>A lance quad: UV is metres along and -1 to 1 across; UV2 is the fade and the kind plus a seed.</summary>
    private void AddQuad(Vector2 from, Vector2 to, float width, float fade, float kind, float seed)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 0.1f)
            return;

        if (_count + 6 > _vertices.Length)
            Array.Resize(ref _vertices, _vertices.Length * 2);

        var half = new Vector2(-delta.Y, delta.X) / length * (width / 2f);
        var data = new Vector2(fade, kind + Math.Clamp(MathF.Abs(seed) % 1f, 0f, 0.98f));
        var a = Vertex(from + half, new Vector2(0f, 1f), data);
        var b = Vertex(from - half, new Vector2(0f, -1f), data);
        var c = Vertex(to + half, new Vector2(length, 1f), data);
        var d = Vertex(to - half, new Vector2(length, -1f), data);
        _vertices[_count++] = a;
        _vertices[_count++] = b;
        _vertices[_count++] = c;
        _vertices[_count++] = b;
        _vertices[_count++] = d;
        _vertices[_count++] = c;
    }

    private static DrawVertexUV2DColor Vertex(Vector2 position, Vector2 uv, Vector2 data)
    {
        return new DrawVertexUV2DColor(position, uv, Color.White) { UV2 = data };
    }

    #endregion

    #region Spirals

    /// <summary>Arms of light that unwind as logarithmic spirals where a lance lands.</summary>
    private void DrawSpirals(DrawingHandleWorld handle, MapId map, TimeSpan now, float time, bool still)
    {
        foreach (var lance in _system.Lances)
        {
            if (lance.Event.Map != map)
                continue;

            var u = (float) (now - lance.Fired).TotalSeconds / WGLatticeWrathSystem.LanceLife(lance.Event.Kind);
            if (u is < 0f or >= 1f)
                continue;

            var (arms, size) = lance.Event.Kind switch
            {
                WGLatticeLance.Hymn => (9, 30f),
                WGLatticeLance.Lash => (3, 5f),
                _ => (5, 12f),
            };

            var fade = (1f - u) * (1f - u);
            var spin = still ? lance.Seed * 6f : lance.Seed * 6f + time * 1.6f;
            var reach = MathF.Min(1f, u * 4f + 0.15f);
            foreach (var to in lance.Event.To)
            {
                for (var arm = 0; arm < arms; arm++)
                {
                    var start = spin + arm * MathF.Tau / arms;
                    var last = to;
                    const int steps = 18;
                    for (var step = 1; step <= steps; step++)
                    {
                        var s = step / (float) steps * reach;
                        // r = a·e^(bθ)
                        var radius = size * 0.12f * MathF.Exp(2.1f * s);
                        var angle = start + s * 3.2f;
                        var point = to + new Angle(angle).ToVec() * radius;
                        var colour = WGLatticeWrathSystem.Iris(lance.Seed + s * 0.6f + arm * 0.07f, fade * (1f - s * 0.6f));
                        WGLatticeDraw.Line(handle, last, point, (0.35f - 0.25f * s) * (size / 12f), colour);
                        last = point;
                    }
                }
            }
        }
    }

    #endregion

    #region Tethers

    /// <summary>Standing-wave strings from the core to each mark, climbing harmonics as the charge builds.</summary>
    private void DrawTethers(DrawingHandleWorld handle, MapId map, TimeSpan now, float time, bool still)
    {
        var transforms = _entities.System<SharedTransformSystem>();
        var marks = _entities.EntityQueryEnumerator<WGLatticeMarkComponent, TransformComponent>();
        while (marks.MoveNext(out var mark, out var xform))
        {
            if (xform.MapID != map)
                continue;

            var to = transforms.GetWorldPosition(xform);
            var age = (float) (now - mark.FireAt).TotalSeconds + mark.ChargeSeconds;
            var charge = mark.ChargeSeconds > 0f ? Math.Clamp(age / mark.ChargeSeconds, 0f, 1f) : 1f;
            var heavy = mark.Heavy ? 2.2f : 1f;
            var appear = Math.Clamp(age / AppearSeconds, 0f, 1f);
            DrawReticle(handle, to, charge, heavy, age, appear, time, still);

            if (mark.Source is not { } source || !_entities.TryGetComponent<TransformComponent>(source, out var sourceXform)
                || sourceXform.MapID != map)
                continue;

            var from = transforms.GetWorldPosition(sourceXform);
            var along = to - from;
            var length = along.Length();
            if (length < 1f)
                continue;

            var side = new Vector2(-along.Y, along.X) / length;
            var harmonic = 1 + (int) (charge * 5f);
            var taut = MathF.Max(0f, (charge - 0.85f) / 0.15f);
            var amplitude = still ? 0f : ((1f - charge) * MathF.Min(length * 0.03f, 7f) + 0.4f) * (1f - taut) * heavy;
            var hum = 7f + 26f * charge;
            var strands = mark.Heavy ? 5 : 3;

            WGLatticeDraw.Line(handle, from, to, (0.9f + 1.4f * charge) * heavy, WGLatticeWrathSystem.Violet.WithAlpha((0.05f + 0.12f * charge) * appear));

            for (var node = 1; node < harmonic; node++)
            {
                var point = from + along * (node / (float) harmonic);
                var pulse = still ? 0.6f : 0.5f + 0.5f * MathF.Sin(time * hum * 0.5f + node);
                handle.DrawCircle(point, (0.18f + 0.22f * charge) * heavy * (0.7f + 0.3f * pulse),
                    Color.InterpolateBetween(WGLatticeWrathSystem.Iris(node * 0.15f + time * 0.3f), Color.White, 0.4f + 0.6f * taut)
                        .WithAlpha((0.5f + 0.5f * pulse) * appear));
            }

            for (var strand = 0; strand < strands; strand++)
            {
                var phase = strand * 2.1f;
                var swing = MathF.Sin(time * hum + phase);
                var colour = WGLatticeWrathSystem.Iris(strand * 0.2f + time * 0.3f);
                if (taut > 0f)
                    colour = Color.InterpolateBetween(colour, Color.White, taut);

                colour = colour.WithAlpha((0.3f + 0.6f * charge) * appear);
                var width = (0.1f + 0.25f * charge + 0.2f * taut) * heavy;
                var last = from;
                for (var step = 1; step <= TetherSteps; step++)
                {
                    var s = step / (float) TetherSteps;
                    var point = from + along * s + side * MathF.Sin(harmonic * MathF.PI * s) * swing * amplitude;
                    WGLatticeDraw.Line(handle, last, point, width, colour);
                    last = point;
                }
            }
        }
    }

    /// <summary>The anchor glyph at a mark's heart, opening as it appears and closing as it charges.</summary>
    private static void DrawReticle(DrawingHandleWorld handle, Vector2 at, float charge, float heavy, float age, float appear,
        float time, bool still)
    {
        var radius = MarkRadius(charge, heavy, age);
        var alpha = (0.5f + 0.45f * charge) * appear;
        var glow = still ? 0.5f : 0.5f + 0.5f * MathF.Sin(time * (2.2f + 9f * charge));
        WGLatticeDraw.AnchorGlyph(handle, at, radius, glow, 0.14f * heavy, WGLatticeWrathSystem.Iris(time * 0.2f, alpha));
        WGLatticeDraw.Polygon(handle, at, radius * ScriptRing, 48, 0f, 0.05f * heavy, WGLatticeWrathSystem.Violet.WithAlpha(alpha * 0.45f));
    }

    /// <summary>How long a mark takes to open out when it is painted, in seconds.</summary>
    public const float AppearSeconds = 0.35f;

    /// <summary>A mark's glyph radius: opening as it appears, closing as it charges.</summary>
    public static float MarkRadius(float charge, float heavy, float age)
    {
        var open = Math.Clamp(age / AppearSeconds, 0f, 1f);
        open = 1f - (1f - open) * (1f - open);
        return (3.2f - 1.6f * charge) * heavy * (0.4f + 0.6f * open);
    }

    /// <summary>How far out from a mark's glyph its script runs, in glyph radii.</summary>
    public const float ScriptRing = 2.3f;

    #endregion

    private void DrawRings(DrawingHandleWorld handle, MapId map, TimeSpan now)
    {
        foreach (var (ringMap, at, when, size) in _system.Rings)
        {
            if (ringMap != map)
                continue;

            var u = (float) (now - when).TotalSeconds / 1.1f;
            if (u is < 0f or >= 1f)
                continue;

            var grown = 1f - (1f - u) * (1f - u) * (1f - u);
            var fade = (1f - u) * (1f - u);
            var turn = (at.X + at.Y) * 0.1f + u * 0.9f;
            WGLatticeDraw.Polygon(handle, at, size * grown, 6, turn, 0.15f + 1.2f * fade, WGLatticeWrathSystem.Iris(u + turn, 0.8f * fade));
            WGLatticeDraw.Polygon(handle, at, size * grown * 0.8f, 6, turn + MathF.PI / 6f, 0.1f + 0.5f * fade,
                WGLatticeWrathSystem.Pale.WithAlpha(0.6f * fade));
            if (u < 0.3f)
                WGLatticeDraw.AnchorGlyph(handle, at, size * 0.18f, 1f - u / 0.3f, 0.3f, Color.White.WithAlpha((0.3f - u) / 0.3f));
        }
    }

    private void DrawMotes(DrawingHandleWorld handle, MapId map, Box2 view)
    {
        foreach (var mote in _system.Motes)
        {
            if (mote.Map != map)
                continue;

            var at = WGLatticeWrathSystem.MotePosition(mote);
            if (!view.Contains(at))
                continue;

            var u = mote.Age / mote.Life;
            var hang = mote.Kind == WGLatticeWrathSystem.MoteKind.Hang;
            var alpha = MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.2f)) * (hang ? 0.7f : 1f);
            var size = mote.Size * (hang ? 1f - 0.6f * u : 1f);
            var colour = WGLatticeWrathSystem.Iris(mote.Hue + u * 0.5f);
            var halo = Box2.CenteredAround(at, new Vector2(size * 3f, size * 3f));
            handle.DrawRect(new Box2Rotated(halo, new Angle(MathF.PI / 4f), at), colour.WithAlpha(alpha * 0.18f));
            var heart = Box2.CenteredAround(at, new Vector2(size, size));
            handle.DrawRect(new Box2Rotated(heart, new Angle(MathF.PI / 4f), at),
                Color.InterpolateBetween(colour, Color.White, 0.5f).WithAlpha(alpha));
        }
    }
}
