using System.Numerics;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Robust.Shared.Map.Components;
using Content.Shared.Damage.Components;
using Content.Client._Mono.Tiles;
using Content.Shared._Mono.Tiles;
using Content.Shared._WG.Liquids;

namespace Content.Client._WG.Liquids;

/// <summary>Moves the existing wading shader's waterline with the local column.</summary>
public sealed partial class WGLiquidVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private WGLiquidSystem _liquids = default!;

    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    private static readonly SoundSpecifier Splash = new SoundPathSpecifier("/Audio/Effects/Fluids/watersplash.ogg");
    private WGWakeOverlay _wake = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializeObjects();
        SubscribeNetworkEvent<WGSplashdownEvent>(OnSplashdown);
        _overlays.AddOverlay(_wake = new WGWakeOverlay());
        SubscribeLocalEvent<TileShaderTargetComponent, MoveEvent>(OnStep);
        SubscribeLocalEvent<TileShaderTargetComponent, TileShaderParametersEvent>(OnWaterline);
    }

    public override void Shutdown()
    {
        _liquids.SurfaceChanged -= OnSurfaceChanged;
        _overlays.RemoveOverlay<WGWakeOverlay>();
        base.Shutdown();
    }

    /// <summary>Compose a gentle tread or forward stroke with the existing reversible pixel shift.</summary>
    public void AddStroke(EntityUid uid, ref Vector2 offset, ref Angle tilt)
    {
        if (!_liquids.Swimming(uid) || !TryComp<InputMoverComponent>(uid, out var mover) ||
            _mobs.IsIncapacitated(uid) || !HasComp<HumanoidAppearanceComponent>(uid))
            return;

        var buttons = SharedMoverController.GetNormalizedMovement(mover.HeldMoveButtons);
        var moving = (buttons & MoveButtons.AnyDirection) != 0;
        var phase = (float) _time.CurTime.TotalSeconds * (moving ? 7f : 3.2f) + (int) uid % 17;
        var side = (buttons & MoveButtons.Right) != 0 ? -1 : (buttons & MoveButtons.Left) != 0 ? 1 : 0;
        var lean = _liquids.OpenSea(Transform(uid)) ? 31f : 13f;
        offset.Y += (moving ? 0.052f : 0.028f) * MathF.Sin(phase);
        tilt += Angle.FromDegrees(side * lean + (moving ? 5f : 1.8f) * MathF.Cos(phase));
    }

    private void OnSplashdown(WGSplashdownEvent ev)
    {
        if (!TryGetEntity(ev.Map, out var map))
            return;

        _audio.PlayStatic(Splash, Filter.Local(), new EntityCoordinates(map.Value, ev.Centre), false);
        var id = Transform(map.Value).MapID;
        for (var i = 0; i < 16; i++)
        {
            var angle = i * MathF.Tau / 16;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            _wake.Add(id, ev.Centre + direction * ev.Radius, 1.8f, 0f);
        }
    }

    private void OnStep(Entity<TileShaderTargetComponent> ent, ref MoveEvent ev)
    {
        if (!_immersed.ContainsKey(ent) || !HasComp<InputMoverComponent>(ent) ||
            ev.NewPosition.Position.Floored() == ev.OldPosition.Position.Floored() ||
            _liquids.Contact(ent, out var tile) is not { Depth: > 0 } water)
            return;
        var glow = 0f;
        if (water.Infinite && TryComp<MapLightComponent>(ev.Component.MapUid, out var light) &&
            light.AmbientLightColor.G < 0.36f && _turf.GetContentTileDefinition(tile).WGSeabedTile != null)
            glow = Math.Clamp((0.36f - light.AmbientLightColor.G) * 4f, 0f, 1f);

        _wake.Add(ev.Component.MapID, _transform.GetWorldPosition(ent.Owner),
            0.35f + MathF.Min(water.Depth, 1f) * 0.22f, glow);
    }

    private void OnWaterline(Entity<TileShaderTargetComponent> ent, ref TileShaderParametersEvent args)
    {
        var water = _liquids.Contact(ent);
        if (water.Depth <= 0 && args.Tile.WGLiquidDepth <= 0 && args.Tile.WGBasinDepth == 0)
            return;
        var height = 1f;
        if (TryComp<SpriteComponent>(ent, out var sprite))
        {
            var bounds = _sprites.GetLocalBounds((ent.Owner, sprite));
            // The post-shader target already follows pixel shifts. Ignore oversized equipment layers on humanoids.
            height = MathF.Max(0.01f, HasComp<HumanoidAppearanceComponent>(ent)
                ? MathF.Abs(sprite.Scale.Y) : bounds.Height);
            args.Shader.SetParameter("GROUND", -height * 0.5f - bounds.Center.Y);
        }

        args.Shader.SetParameter("TINT", water.Tint);
        args.Shader.SetParameter("SURFACE_COLOR", Color.InterpolateBetween(water.Tint, Color.White, 0.56f).WithAlpha(0.8f));
        if (_immersed.TryGetValue(ent, out var entry) && !HasComp<Content.Shared.Mobs.Components.MobStateComponent>(ent))
        {
            ObjectWaterline(ent, entry, water, height, ref args);
            return;
        }

        args.Shader.SetParameter("WG_VERTICAL_OFFSET", 0f);
        var reserve = TryComp<StaminaComponent>(ent, out var stamina)
            ? WGSwimming.Reserve(stamina) / Math.Max(1f, stamina.CritThreshold) : 1f;
        if (water.Depth >= 0.45f && _liquids.Supported(ent.Owner))
            reserve = 1f;
        args.Shader.SetParameter("SUBMERGE_HEIGHT", WGSwimming.Waterline(water.Depth, height, reserve, _liquids.HeadUnder(ent.Owner, water)));
        args.Shader.SetParameter("TINT_STRENGTH", 0.48f);
        args.Shader.SetParameter("SUBMERGED_ALPHA", 0.58f);
        args.Shader.SetParameter("WAVE_AMPLITUDE", 0.017f);
    }
}
