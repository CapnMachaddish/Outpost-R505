using System.Numerics;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Liquids;

/// <summary>Local wet prints, small schools, suspended silt and a fading view into the depths.</summary>
public sealed partial class WGOceanOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly SharedMapSystem _map;
    private readonly SharedTransformSystem _transform;
    private readonly TurfSystem _turf;
    private readonly ShaderInstance _fog;
    private static readonly ProtoId<ShaderPrototype> FogShader = "GradientCircleMask";
    private readonly record struct Print(Vector2 Position, float Angle, TimeSpan Born, float Strength);
    private readonly Queue<Print> _prints = new(8);
    private static readonly ResPath Fish = new("/Textures/_WG/Fishing/fishing.rsi");
    private Texture? _print;
    private Texture? _bass;
    private Texture? _sunfish;
    private WGWaterView _view;
    private EntityUid? _grid;
    private Vector2 _last;
    private TimeSpan _wetUntil;
    private float _stride;
    private TimeSpan _stirred;
    private Vector2 _siltOrigin;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

    public WGOceanOverlay()
    {
        IoCManager.InjectDependencies(this);
        _map = _entities.System<SharedMapSystem>();
        _transform = _entities.System<SharedTransformSystem>();
        _turf = _entities.System<TurfSystem>();
        _fog = _prototypes.Index(FogShader).InstanceUnique();
        _fog.SetParameter("time", 0f);
        _fog.SetParameter("color", new Vector3(0.005f, 0.045f, 0.085f));
        ZIndex = 14;
    }

    /// <summary>Forget local marks on leaving a grid or switching characters.</summary>
    public void Clear()
    {
        _prints.Clear();
        _grid = null;
        _view = default;
        _wetUntil = _stirred = TimeSpan.Zero;
        _stride = 0f;
    }

    /// <summary>Sample the local player's footsteps once per movement interval, outside prediction.</summary>
    public void Observe(TransformComponent xform, WGWaterView view, TimeSpan now)
    {
        var pos = xform.LocalPosition;
        if (xform.GridUid == null || xform.ParentUid != xform.GridUid)
        {
            Clear();
            return;
        }
        if (_grid != xform.GridUid || Vector2.DistanceSquared(pos, _last) > 4f)
        {
            Clear();
            _grid = xform.GridUid;
            _last = pos;
        }

        _view = view;
        var delta = pos - _last;
        if (view.Feet > 0f && view.Submerged == 0f)
            _wetUntil = now + TimeSpan.FromSeconds(4);
        if (delta.LengthSquared() < 0.25f)
            return;

        if (view.Submerged > 0f && now - _stirred > TimeSpan.FromSeconds(0.65))
        {
            _siltOrigin = _last;
            _stirred = now;
        }
        _last = pos;
        if (view.Feet > 0f || view.Submerged > 0f || _wetUntil <= now)
            return;

        var dir = Vector2.Normalize(delta);
        _stride = _stride > 0f ? -0.095f : 0.095f;
        if (_prints.Count == 8)
            _prints.Dequeue();
        var foot = pos + new Vector2(-dir.Y, dir.X) * _stride;
        _prints.Enqueue(new Print(foot, MathF.Atan2(dir.Y, dir.X), now, (float) (_wetUntil - now).TotalSeconds / 4f));
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var now = _time.RealTime;
        if (!_view.Sea && !_view.Beach && _view.Submerged <= 0f && _prints.Count == 0 && _wetUntil <= now)
            return;
        if (_grid is not { } grid ||
            _player.LocalEntity is not { } uid || !_entities.TryGetComponent(uid, out EyeComponent? eye) ||
            args.Viewport.Eye != eye.Eye || !_entities.TryGetComponent(uid, out TransformComponent? actor) ||
            actor.MapID != args.MapId || actor.GridUid != grid || actor.ParentUid != grid)
            return;

        var handle = args.WorldHandle;
        var t = (float) now.TotalSeconds;
        if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
        {
            var matrix = _transform.GetWorldMatrix(grid);
            while (_prints.TryPeek(out var oldest) && (now - oldest.Born).TotalSeconds >= 3)
                _prints.Dequeue();
            foreach (var mark in _prints)
            {
                var fade = 1f - (float) (now - mark.Born).TotalSeconds / 3f;
                var tint = new Color(0.06f, 0.17f, 0.21f, 0.52f * mark.Strength * fade);
                handle.SetTransform(Matrix3x2.CreateRotation(mark.Angle) * Matrix3x2.CreateTranslation(mark.Position) * matrix);
                _print ??= _entities.System<SpriteSystem>().Frame0(new SpriteSpecifier.Rsi(
                    new ResPath("/Textures/_WG/Liquids/seabed.rsi"), "print"));
                handle.DrawTextureRect(_print, Box2.CenteredAround(Vector2.Zero, Vector2.One), tint);
            }
            if ((_view.Sea || _view.Beach) && _entities.TryGetComponent(grid, out MapGridComponent? mapGrid))
                DrawSchools(args, (grid, mapGrid), actor.LocalPosition, matrix, t);
            handle.SetTransform(Matrix3x2.Identity);
            return;
        }

        var centre = _transform.GetWorldPosition(actor);
        if (_view.Submerged > 0f)
            DrawDepth(args, centre, t);
    }

    /// <summary>Sample only the nine neighbouring schools, anchored to their own patch of ocean.</summary>
    private void DrawSchools(in OverlayDrawArgs args, Entity<MapGridComponent> grid, Vector2 swimmer, Matrix3x2 matrix, float t)
    {
        var sprites = _entities.System<SpriteSystem>();
        _bass ??= sprites.Frame0(new SpriteSpecifier.Rsi(Fish, "wgfishseabass"));
        _sunfish ??= sprites.Frame0(new SpriteSpecifier.Rsi(Fish, "wgfishsunfish"));
        var origin = (swimmer / 9f).Floored();
        var camera = (float) (args.Viewport.Eye?.Rotation ?? Angle.Zero);
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            var cell = origin + new Vector2i(x, y);
            var seed = cell.X * 73 + cell.Y * 139;
            var phase = t * 0.4f + seed;
            var centre = ((Vector2) cell + new Vector2(0.5f)) * 9f +
                         new Vector2(2.8f * MathF.Sin(phase), 1.65f * MathF.Sin(phase * 2f));
            var travel = new Vector2(MathF.Cos(phase), MathF.Cos(phase * 2f) * 0.8f);
            var texture = (seed & 1) == 0 ? _bass : _sunfish;
            for (var i = 0; i < 6; i++)
            {
                var beat = t * 4f + i * 2.4f;
                var offset = new Vector2(MathF.Sin(i * 2.4f + seed), MathF.Cos(i * 2.4f + seed)) * (0.25f + i * 0.2f);
                var pos = centre + offset + new Vector2(0.09f * MathF.Sin(beat), 0.13f * MathF.Cos(beat * 0.6f));
                var away = pos - swimmer;
                var range = away.Length();
                if (range > 10f)
                    continue;

                var flee = Math.Clamp(1f - range / 3f, 0f, 1f);
                var scatter = away / Math.Max(0.3f, range) * (flee * 2.3f);
                pos += scatter;
                var world = Vector2.Transform(pos, matrix);
                if (!args.WorldAABB.Contains(world) || !_map.TryGetTile(grid.Comp, pos.Floored(), out var tile))
                    continue;

                var def = _turf.GetContentTileDefinition(tile);
                if (def.WGBedDepth <= 0f && def.WGSeabedTile == null)
                    continue;
                if (!_map.TryFindGridAt(args.MapId, world, out var surface, out _) || surface != grid.Owner)
                    continue;

                var heading = travel + scatter;
                var angle = MathF.Atan2(-heading.Y, -heading.X) + 0.13f * MathF.Sin(beat * 2f);
                var size = 0.46f + i * 0.045f;
                var alpha = Math.Clamp((10f - range) * 0.5f, 0f, 1f) * (def.WGBedDepth > 0f ? 0.82f : 0.44f);
                // The source art faces left. Keep the dorsal fin on top on a turn.
                var flip = Matrix3x2.CreateScale(1f, MathF.Cos(angle + camera) < 0f ? -1f : 1f);
                args.WorldHandle.SetTransform(flip * Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(world));
                args.WorldHandle.DrawTextureRect(texture, Box2.CenteredAround(Vector2.Zero, new Vector2(size)),
                    new Color(0.65f, 0.93f, 1f, alpha));
            }
        }
    }

    /// <summary>Darken the periphery, leaving the diver and the terrain immediately around them clear.</summary>
    private void DrawDepth(in OverlayDrawArgs args, Vector2 centre, float t)
    {
        var handle = args.WorldHandle;
        var width = args.ViewportBounds.Width;
        var inner = (0.27f - _view.Darkness * 0.18f) * width;
        var outer = (0.67f - _view.Darkness * 0.24f) * width;
        _fog.SetParameter("innerCircleRadius", inner);
        _fog.SetParameter("innerCircleMaxRadius", inner);
        _fog.SetParameter("outerCircleRadius", outer);
        _fog.SetParameter("outerCircleMaxRadius", outer);
        _fog.SetParameter("darknessAlphaOuter", 0.35f + _view.Darkness * 0.54f);
        handle.UseShader(_fog);
        handle.DrawRect(args.WorldAABB, Color.White);
        handle.UseShader(null);

        var drift = new Vector2(t * 0.13f, t * 0.035f);
        var origin = ((centre - drift) / 2.3f).Floored();
        for (var i = -6; i <= 6; i++)
        for (var j = -4; j <= 4; j++)
        {
            var cell = origin + new Vector2i(i, j);
            var seed = cell.X * 39 + cell.Y * 151;
            var point = (Vector2) cell * 2.3f + drift +
                        new Vector2(MathF.Cos(seed + t * 0.24f), MathF.Sin(seed * 3f + t * 0.43f));
            if (args.WorldAABB.Contains(point))
                handle.DrawRect(Box2.CenteredAround(point, new Vector2(0.045f)),
                    new Color(0.65f, 0.9f, 0.88f, 0.22f + 0.14f * MathF.Sin(seed + t)));
        }

        var age = (float) (_time.RealTime - _stirred).TotalSeconds;
        if (_stirred != TimeSpan.Zero && age < 1f)
        {
            var feet = Vector2.Transform(_siltOrigin, _transform.GetWorldMatrix(_grid!.Value));
            for (var i = 0; i < 9; i++)
            {
                var offset = new Vector2(MathF.Cos(i * 2.4f), MathF.Sin(i * 2.4f)) * (0.17f + age * 0.45f);
                handle.DrawCircle(feet + offset, 0.06f + age * 0.06f, new Color(0.75f, 0.73f, 0.52f, 0.19f * (1f - age)));
            }
        }

        handle.SetTransform(centre, -(args.Viewport.Eye?.Rotation ?? Angle.Zero));
        for (var i = 0; i < _view.Bubbles; i++)
        {
            var life = (t / 2.7f + i * 0.075f) % 1f;
            var p = new Vector2(0.15f * MathF.Sin(life * 7f + i), 0.19f + life * 1.4f);
            var radius = 0.038f + 0.018f * (i % 3) + 0.02f * life;
            var color = new Color(0.76f, 0.96f, 1f, 0.8f * (1f - life));
            handle.DrawCircle(p, radius, color, false);
            handle.DrawRect(Box2.CenteredAround(p + new Vector2(-radius, radius) * 0.55f, new Vector2(0.034f)), color);
        }
        handle.SetTransform(Matrix3x2.Identity);
    }
}
