using System.Numerics;
using Content.Client._WG.Remade;
using Content.Shared._WG.Lattice;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Lattice.Wrath;

/// <summary>Draws the Lattice's Marker glyphs: rings round marks, bursts where fire lands, one per glyph missile.</summary>
public sealed partial class WGLatticeScriptOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _cache = default!;

    /// <summary>Point size of the glyph font; the draw scale follows the zoom.</summary>
    private const int FontSize = 16;

    /// <summary>Seconds between the glyphs' rewrites while a mark charges.</summary>
    private const float Rewrite = 0.12f;

    /// <summary>Seconds it takes to write a mark's whole ring in.</summary>
    private const float WriteIn = 0.6f;

    /// <summary>Seconds a glyph flares after it is written.</summary>
    private const float Flare = 0.18f;

    private readonly WGLatticeWrathSystem _system;
    private readonly Font _font;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGLatticeScriptOverlay(WGLatticeWrathSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _font = WGMonolithTheme.Glyphs(_cache, FontSize);
    }

    /// <summary>A Marker glyph for any number: the font draws each capital letter as one.</summary>
    public static char Glyph(int index) => (char) ('A' + (index % 26 + 26) % 26);

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null)
            return;

        var toScreen = args.ViewportControl.GetWorldToScreenMatrix();
        var pixelsPerTile = MathF.Sqrt(toScreen.M11 * toScreen.M11 + toScreen.M12 * toScreen.M12);
        if (pixelsPerTile < 4f)
            return;

        // About half a tile tall at any zoom.
        var scale = Math.Clamp(pixelsPerTile * 0.55f / FontSize, 0.3f, 5f);
        var handle = args.ScreenHandle;
        var now = _timing.CurTime;
        var time = (float) _timing.RealTime.TotalSeconds;
        var still = _system.Still;
        var transforms = _entities.System<SharedTransformSystem>();

        var marks = _entities.EntityQueryEnumerator<WGLatticeMarkComponent, TransformComponent>();
        while (marks.MoveNext(out var uid, out var mark, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var age = (float) (now - mark.FireAt).TotalSeconds + mark.ChargeSeconds;
            var charge = mark.ChargeSeconds > 0f ? Math.Clamp(age / mark.ChargeSeconds, 0f, 1f) : 1f;
            var heavy = mark.Heavy ? 2.2f : 1f;
            var locked = charge > 0.85f;
            var at = transforms.GetWorldPosition(xform);
            var radius = WGLatticeWrathOverlay.MarkRadius(charge, heavy, age) * WGLatticeWrathOverlay.ScriptRing;
            var count = mark.Heavy ? 18 : 12;
            var turn = still || locked ? 0.3f : -time * (0.4f + 1.6f * charge);
            var shift = still || locked ? 0 : (int) (time / Rewrite);
            var seed = uid.Id * 7;
            for (var i = 0; i < count; i++)
            {
                var written = age - WriteIn * i / count;
                if (written < 0f)
                    continue;

                var flare = MathF.Max(0f, 1f - written / Flare);
                var angle = turn + i * MathF.Tau / count;
                var world = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                var glyph = Glyph(i * 7 + seed + shift * (i % 3 + 1));
                var colour = locked
                    ? Color.InterpolateBetween(WGLatticeWrathSystem.Iris(i * 0.08f), Color.White, (charge - 0.85f) / 0.15f)
                    : WGLatticeWrathSystem.Iris(i * 0.08f + time * 0.2f);
                colour = Color.InterpolateBetween(colour, Color.White, flare);
                Write(handle, toScreen, world, glyph, scale * (mark.Heavy ? 1.4f : 1f) * (1f + 0.5f * flare),
                    colour.WithAlpha(MathF.Min(1f, 0.45f + 0.5f * charge + flare)));
            }
        }

        foreach (var (map, at, when, size, seed) in _system.Scripts)
        {
            if (map != args.MapId)
                continue;

            var u = (float) (now - when).TotalSeconds / WGLatticeWrathSystem.ScriptSeconds;
            if (u is < 0f or >= 1f)
                continue;

            var flung = 1f - (1f - u) * (1f - u);
            var count = Math.Clamp((int) (size * 0.6f), 6, 16);
            for (var i = 0; i < count; i++)
            {
                var angle = seed * 0.37f + i * MathF.Tau / count + (still ? 0f : u * 0.8f);
                var reach = size * (0.25f + 0.9f * flung) * (0.8f + 0.4f * ((i * 0.618f + seed * 0.1f) % 1f));
                var world = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach;
                var glyph = Glyph(seed + i * 5 + (still ? 0 : (int) (u * 10f)));
                var colour = Color.InterpolateBetween(Color.White, WGLatticeWrathSystem.Iris(i * 0.1f + u), u);
                Write(handle, toScreen, world, glyph, scale * (1.3f - 0.4f * u), colour.WithAlpha((1f - u) * (1f - u)));
            }
        }

        var missiles = _entities.EntityQueryEnumerator<WGLatticeGlyphVisualsComponent, TransformComponent>();
        while (missiles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var glyph = Glyph(uid.Id + (still ? 0 : (int) (time / 0.25f)));
            Write(handle, toScreen, transforms.GetWorldPosition(xform), glyph, scale * 1.2f, Color.White.WithAlpha(0.9f));
        }
    }

    /// <summary>One glyph centred on a world point.</summary>
    private void Write(DrawingHandleScreen handle, Matrix3x2 toScreen, Vector2 world, char glyph, float scale, Color colour)
    {
        var at = Vector2.Transform(world, toScreen) - new Vector2(FontSize * 0.3f, FontSize * 0.5f) * scale;
        handle.DrawString(_font, at, glyph.ToString(), scale, colour);
    }
}
