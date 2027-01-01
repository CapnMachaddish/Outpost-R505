using System.Numerics;
using Content.Client._Crescent.SpaceBiomes;
using Content.Shared._Crescent.SpaceBiomes;
using Content.Shared._WG.FieldOfDreams;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.FieldOfDreams;

/// <summary>The Field of Dreams' look while the player is on its map: the shader, flakes shed by its trees, motes and its banner.</summary>
public sealed partial class WGFieldOfDreamsVisualsSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>One flake of a tree, in flight.</summary>
    public struct Flake
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Age;
        public float Life;
        public float Size;
        public float Sway;
        public Color Colour;
    }

    /// <summary>How many flakes may be in the air at once.</summary>
    private const int FlakeCap = 500;

    /// <summary>Flakes a tree sheds each second, and how far from the viewer a tree still sheds.</summary>
    private const float ShedRate = 0.9f;
    private const float ShedRange = 18f;

    /// <summary>Motes that come into the air round the viewer each second, and how far out.</summary>
    private const float MoteRate = 4f;
    private static readonly Vector2 MoteReach = new(15f, 10f);

    private static readonly Color Mote = Color.FromHex("#dffff4");

    private static readonly ProtoId<SpaceBiomePrototype> Biome = "WGBiomeFieldOfDreams";

    public readonly List<Flake> Flakes = new();

    private WGFieldOfDreamsOverlay _overlay = default!;
    private WGFieldOfDreamsFlakeOverlay _flakeOverlay = default!;
    private bool _shown;
    private bool _still;
    private Vector2 _viewer;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBiomeSwapMessage>(OnBiome, after: new[] { typeof(SpaceTextDisplaySystem) });
        _overlay = new WGFieldOfDreamsOverlay();
        _flakeOverlay = new WGFieldOfDreamsFlakeOverlay(this);
        Subs.CVar(_config, CCVars.ReducedMotion, still =>
        {
            _still = still;
            _overlay.Still = still;
        }, true);
    }

    /// <summary>The Field's biome holds Fluent keys, which the banner would show as they are: it is given the words instead.</summary>
    private void OnBiome(ref SpaceBiomeSwapMessage ev)
    {
        if (ev.Id != Biome || !_overlays.TryGetOverlay<SpaceBiomeTextOverlay>(out var banner))
            return;

        var biome = _proto.Index(ev.Id);
        banner.Text = Loc.GetString(biome.Name);
        banner.TextDescription = Loc.GetString(biome.Description);
        banner.CharInterval = TimeSpan.FromSeconds(2f / banner.Text.Length);
        banner.CharIntervalDescription = TimeSpan.FromSeconds(2f / banner.TextDescription.Length);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (!_shown)
            return;

        _overlays.RemoveOverlay(_overlay);
        _overlays.RemoveOverlay(_flakeOverlay);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var map = MapId.Nullspace;
        TransformComponent? xform = null;
        var here = _player.LocalEntity is { } mob && TryComp(mob, out xform)
            && HasComp<WGFieldOfDreamsMapComponent>(xform.MapUid) && (map = xform.MapID) != MapId.Nullspace;
        if (here != _shown)
        {
            _shown = here;
            Flakes.Clear();
            if (xform != null)
                _viewer = _transform.GetWorldPosition(xform);
            if (here)
            {
                _overlay.Map = map;
                _flakeOverlay.Map = map;
                _overlay.Entered = _timing.RealTime;
                _overlays.AddOverlay(_overlay);
                _overlays.AddOverlay(_flakeOverlay);
            }
            else
            {
                _overlays.RemoveOverlay(_overlay);
                _overlays.RemoveOverlay(_flakeOverlay);
            }
        }

        if (here && xform != null)
            UpdateFlakes(frameTime, map, _transform.GetWorldPosition(xform));
    }

    /// <summary>Lets every flake rise and fade, peels new ones off the trees near the viewer, and stirs the motes.</summary>
    private void UpdateFlakes(float frameTime, MapId map, Vector2 viewer)
    {
        // Set down on the far side of the Field, the viewer sees the same place: what is in the air comes too. Taken
        // anywhere else, it is left behind.
        var moved = viewer - _viewer;
        _viewer = viewer;
        var jumped = moved.LengthSquared() > 100f;
        var carried = jumped && (MathF.Abs(MathF.Abs(moved.X) - WGFieldOfDreamsMapComponent.SpanX) < 2f && MathF.Abs(moved.Y) < 2f
            || MathF.Abs(MathF.Abs(moved.Y) - WGFieldOfDreamsMapComponent.SpanY) < 2f && MathF.Abs(moved.X) < 2f);
        if (jumped && !carried)
            Flakes.Clear();

        for (var i = Flakes.Count - 1; i >= 0; i--)
        {
            var flake = Flakes[i];
            flake.Age += frameTime;
            if (flake.Age >= flake.Life)
            {
                Flakes.RemoveAt(i);
                continue;
            }

            if (carried)
                flake.Position += moved;

            // Up, and a little from side to side, slowing as it goes.
            flake.Position += (flake.Velocity + new Vector2(MathF.Sin(flake.Age * 1.1f + flake.Sway) * 0.16f, 0f)) * frameTime;
            flake.Velocity *= 1f - 0.2f * frameTime;
            Flakes[i] = flake;
        }

        // With reduced motion a few still drift.
        var ease = _still ? 0.2f : 1f;
        if (Flakes.Count < FlakeCap && _random.Prob(MathF.Min(1f, MoteRate * ease * frameTime)))
        {
            Flakes.Add(new Flake
            {
                Position = viewer + new Vector2(_random.NextFloat(-MoteReach.X, MoteReach.X), _random.NextFloat(-MoteReach.Y, MoteReach.Y)),
                Velocity = new Vector2(_random.NextFloat(-0.12f, 0.12f), _random.NextFloat(0.02f, 0.16f)),
                Life = _random.NextFloat(6f, 11f),
                Size = _random.NextFloat(0.025f, 0.05f),
                Sway = _random.NextFloat(0f, MathF.PI * 2f),
                Colour = Mote,
            });
        }

        var trees = EntityQueryEnumerator<WGDreamTreeComponent, TransformComponent>();
        while (trees.MoveNext(out _, out var tree, out var xform))
        {
            if (Flakes.Count >= FlakeCap)
                return;

            if (xform.MapID != map)
                continue;

            var at = _transform.GetWorldPosition(xform);
            if ((at - viewer).LengthSquared() > ShedRange * ShedRange || !_random.Prob(MathF.Min(1f, ShedRate * ease * frameTime)))
                continue;

            // From somewhere in the crown, which is drawn above where the tree stands.
            Flakes.Add(new Flake
            {
                Position = at + new Vector2(_random.NextFloat(-1f, 1f), _random.NextFloat(0.6f, 2.6f)),
                Velocity = new Vector2(_random.NextFloat(-0.12f, 0.12f), _random.NextFloat(0.15f, 0.45f)),
                Life = _random.NextFloat(5f, 9f),
                Size = _random.NextFloat(0.03f, 0.055f),
                Sway = _random.NextFloat(0f, MathF.PI * 2f),
                Colour = tree.Flake,
            });
        }
    }
}

/// <summary>The Field's picture: two teals rising softly to white, pink and blue left alone, a glow, a mist; taking hold over a couple of seconds.</summary>
public sealed partial class WGFieldOfDreamsOverlay : Overlay
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGFieldOfDreams";
    private readonly ShaderInstance _shader;

    /// <summary>Seconds for the picture to change once the player arrives.</summary>
    private const float TakeHold = 2.5f;

    public MapId Map;
    public TimeSpan Entered;

    /// <summary>True with reduced motion: the mist stands still.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public override bool RequestScreenTexture => true;

    public WGFieldOfDreamsOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = 195;
        _shader = _proto.Index(Shader).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.MapId == Map;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        // Fragment space has its origin at the bottom left, viewport local space at the top left.
        var viewport = args.Viewport;
        var corner = viewport.LocalToWorld(new Vector2(0f, viewport.Size.Y)).Position;
        var tilesPerPixel = (viewport.LocalToWorld(new Vector2(1f, viewport.Size.Y)).Position - corner).Length();
        if (tilesPerPixel <= 0f)
            return;

        // Where the picture's corner is on the Field, folded onto its repeat: the mist lies on the ground and is the
        // same on both sides of the wrap.
        var origin = new Vector2(Fold(corner.X, WGFieldOfDreamsMapComponent.SpanX), Fold(corner.Y, WGFieldOfDreamsMapComponent.SpanY));
        var strength = Math.Clamp((float) (_timing.RealTime - Entered).TotalSeconds / TakeHold, 0f, 1f);
        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("strength", strength);
        _shader.SetParameter("still", Still);
        _shader.SetParameter("origin", origin);
        _shader.SetParameter("tilesPerPixel", tilesPerPixel);
        args.WorldHandle.UseShader(_shader);
        args.WorldHandle.DrawRect(args.WorldAABB, Color.White);
        args.WorldHandle.UseShader(null);
    }

    private static float Fold(float value, int span)
    {
        return value - MathF.Floor(value / span) * span;
    }
}

/// <summary>The trees' flakes and the motes, drawn over the Field's picture so they keep their own colours.</summary>
public sealed class WGFieldOfDreamsFlakeOverlay : Overlay
{
    private readonly WGFieldOfDreamsVisualsSystem _system;

    public MapId Map;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGFieldOfDreamsFlakeOverlay(WGFieldOfDreamsVisualsSystem system)
    {
        _system = system;
        ZIndex = 196;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.MapId == Map && _system.Flakes.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);
        var view = args.WorldAABB.Enlarged(1f);
        foreach (var flake in _system.Flakes)
        {
            if (!view.Contains(flake.Position))
                continue;

            // It comes out of nothing, hangs, and thins away: a point of light with a faint ring of it round.
            var left = 1f - flake.Age / flake.Life;
            var alpha = MathF.Min(1f, flake.Age / 0.8f) * MathF.Min(1f, left * 2f) * (0.8f + 0.2f * MathF.Sin(flake.Age * 2f + flake.Sway));
            handle.DrawCircle(flake.Position, flake.Size * 2.2f, flake.Colour.WithAlpha(alpha * 0.08f));
            handle.DrawCircle(flake.Position, flake.Size, flake.Colour.WithAlpha(alpha * 0.85f));
        }
    }
}
