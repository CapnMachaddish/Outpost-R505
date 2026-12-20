using System.Numerics;
using Content.Client._WG.EnergyShield;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Wolfmed.Gore;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Liquids;

/// <summary>One masked pass on the composed sprite, before refraction, shields and cloaking.</summary>
public sealed partial class WGCoatingVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private WGEnergyShieldSkinSystem _placement = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    internal const string Pass = "WGCoating";
    private readonly Dictionary<EntityUid, ShaderInstance> _instances = new();
    private readonly HashSet<EntityUid> _changed = new();
    private readonly Dictionary<EntityUid, ShaderInstance> _icons = new();
    private WGSplashOverlay _splash = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCoatingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGCoatingComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGCoatingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGCoatingComponent, BeforePostShaderRenderEvent>(OnDraw);
        InitializeDrips();
        SubscribeNetworkEvent<WGPlumeEvent>(ev =>
        {
            if (TryGetEntity(ev.Grid, out var grid))
                _splash.Add(grid.Value, ev);
        });
        SubscribeNetworkEvent<WGSplashEvent>(OnSplash);
        SubscribeNetworkEvent<WolfmedSprayEvent>(ev =>
        {
            if (TryGetEntity(ev.Parent, out var parent))
                _splash.Add(parent.Value, ev);
        });
        _overlays.AddOverlay(_splash = new WGSplashOverlay());
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<WGSplashOverlay>();
        foreach (var shader in _instances.Values)
            shader.Dispose();
        _instances.Clear();
        foreach (var shader in _icons.Values)
            shader.Dispose();
        _icons.Clear();
        base.Shutdown();
    }

    private void OnStartup(Entity<WGCoatingComponent> ent, ref ComponentStartup ev) => _changed.Add(ent);
    private void OnState(Entity<WGCoatingComponent> ent, ref AfterAutoHandleStateEvent ev) => _changed.Add(ent);
    private void OnShutdown(Entity<WGCoatingComponent> ent, ref ComponentShutdown ev)
    {
        _changed.Remove(ent);
        Release(ent);
    }

    private void Release(EntityUid uid)
    {
        if (_icons.Remove(uid, out var icon))
            icon.Dispose();
        if (!_instances.Remove(uid, out var shader))
            return;
        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprites.RemovePostShader((uid, sprite), Pass);
        shader.Dispose();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _splash.ExpireBlood();
        foreach (var uid in _changed)
        {
            if (!TryComp<WGCoatingComponent>(uid, out var comp) || comp.Visible.Coverage <= 0 && comp.BootBlood.A <= 0 ||
                !TryComp<SpriteComponent>(uid, out var sprite))
            {
                Release(uid);
                continue;
            }

            if (!_instances.TryGetValue(uid, out var shader))
            {
                shader = _proto.Index<ShaderPrototype>(Pass).InstanceUnique();
                _instances.Add(uid, shader);
                _sprites.SetPostShader((uid, sprite), new SpriteComponent.PostShaderArgs(Pass, shader)
                {
                    Before = new[] { "interaction-outline", "TileEntityShader", WGEnergyShieldSkinSystem.Pass, "Stealth" },
                    RaiseShaderEvent = true,
                });
            }

            _placement.PlaceSpriteDefault((uid, sprite), shader);
            if (comp.Visible.Soaked(_time.CurTime))
                TrackDrips(uid);
            SetStain(comp.Visible, shader);
            shader.SetParameter("boot_blood", comp.BootBlood);
            if (_icons.TryGetValue(uid, out var icon))
                SetStain(comp.Visible, icon);
        }
        _changed.Clear();
        UpdateDrips();
    }

    private static void SetStain(WGStain stain, ShaderInstance shader)
    {
        shader.SetParameter("tint", stain.Tint);
        shader.SetParameter("face", stain.Face);
        shader.SetParameter("coverage", stain.Coverage);
        shader.SetParameter("seed", stain.Seed);
        shader.SetParameter("finish", (float) stain.Finish);
        if (stain.Impacts is { } spots)
        {
            // Contact acid without a projectile starts with a single central patch.
            shader.SetParameter("spot_a", spots.A.Z > 0f ? spots.A : new Vector3(0f, 0f, 0.25f));
            shader.SetParameter("spot_b", spots.B);
            shader.SetParameter("spot_c", spots.C);
        }
        else
            shader.SetParameter("spot_a", Vector3.Zero);
    }

    private void OnDraw(Entity<WGCoatingComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id != Pass)
            return;
        _placement.PlaceSprite(ent, args, entitySpace: ent.Comp.Visible.Impacts != null);
        if (ent.Comp.BootBlood.A > 0)
            args.Shader.SetParameter("boot_up", args.Sprite.Rotation.RotateVec(Vector2.UnitY));
        SetWetness(ent.Comp.Visible, args.Shader);
    }

    private void SetWetness(WGStain stain, ShaderInstance shader)
    {
        var left = stain.WetUntil == TimeSpan.MaxValue
            ? 2f + (float) (60 - _time.CurTime.TotalSeconds % 60)
            : (float) (stain.WetUntil - _time.CurTime).TotalSeconds;
        var fade = stain.Finish == WGFinish.Acid ? 1f : 7f;
        var wet = stain.Finish == WGFinish.Blood ? stain.Freshness(_time.CurTime) : Math.Clamp(left / fade, 0f, 1f);
        shader.SetParameter("wet", wet);
        shader.SetParameter("phase", Math.Max(0f, left));
    }

    /// <summary>Sample the item's own layers directly. UI clipping can leave stale pixels in pooled world targets.</summary>
    public ShaderInstance? InventoryShader(EntityUid uid)
    {
        if (!_instances.ContainsKey(uid) || !HasComp<ItemComponent>(uid) ||
            !TryComp<WGCoatingComponent>(uid, out var coat) || !TryComp<SpriteComponent>(uid, out var sprite))
            return null;

        if (!_icons.TryGetValue(uid, out var icon))
        {
            icon = _proto.Index<ShaderPrototype>(Pass).InstanceUnique();
            _icons.Add(uid, icon);
            SetStain(coat.Visible, icon);
            _placement.PlaceSpriteDefault((uid, sprite), icon);
            // A layer's UV2 covers its whole quad, with no post-processing margin.
            icon.SetParameter("sprite_box", new Vector4(0f, 0f, 1f, 1f));
        }

        SetWetness(coat.Visible, icon);
        return icon;
    }

    /// <summary>Scope the icon shader to a single draw and restore the caller's shader afterwards.</summary>
    public IconScope DrawIcon(EntityUid uid, DrawingHandleBase handle) => new(handle, InventoryShader(uid));

    public readonly struct IconScope : IDisposable
    {
        private readonly DrawingHandleBase? _handle;
        private readonly ShaderInstance? _previous;

        internal IconScope(DrawingHandleBase handle, ShaderInstance? shader)
        {
            if (shader == null)
                return;
            _handle = handle;
            _previous = handle.GetShader();
            handle.UseShader(shader);
        }

        public void Dispose() => _handle?.UseShader(_previous);
    }

    private void OnSplash(WGSplashEvent ev)
    {
        if (TryGetEntity(ev.Grid, out var grid))
            _splash.Add(grid.Value, ev);
    }
}
