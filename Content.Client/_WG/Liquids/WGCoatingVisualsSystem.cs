using System.Numerics;
using Content.Client._WG.EnergyShield;
using Content.Client._WG.Genitals;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Wolfmed.Gore;
using Content.Shared.Humanoid;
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
    [Dependency] private GenitalsVisualizerSystem _genitals = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    internal const string Pass = "WGCoating";
    private readonly Dictionary<EntityUid, ShaderInstance> _instances = new();
    [Dependency] private SharedTransformSystem _transform = default!;
    private readonly Dictionary<EntityUid, (WGStain Body, WGStain Face)> _local = new();
    private readonly HashSet<EntityUid> _changed = new();
    private readonly Dictionary<EntityUid, ShaderInstance> _icons = new();
    private WGSplashOverlay _splash = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCoatingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGCoatingComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGCoatingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SpriteComponent, BeforePostShaderRenderEvent>(OnDraw);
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
        _local.Clear();
        foreach (var shader in _icons.Values)
            shader.Dispose();
        _icons.Clear();
        base.Shutdown();
    }

    private void OnStartup(Entity<WGCoatingComponent> ent, ref ComponentStartup ev) => _changed.Add(ent);
    private void OnState(Entity<WGCoatingComponent> ent, ref AfterAutoHandleStateEvent ev) => _changed.Add(ent);
    private void OnShutdown(Entity<WGCoatingComponent> ent, ref ComponentShutdown ev)
    {
        if (_local.ContainsKey(ent))
            _changed.Add(ent);
        else
        {
            _changed.Remove(ent);
            Release(ent);
        }
    }

    /// <summary>Whether this client has a transient stain in addition to any public coating.</summary>
    public bool HasLocalStains(EntityUid uid) => _local.ContainsKey(uid);

    /// <summary>Composite viewer-only marks without changing the replicated coating or inventory icons.</summary>
    internal void SetLocalStains(EntityUid uid, WGStain body, WGStain face)
    {
        _local[uid] = (body, face);
        _changed.Add(uid);
        if (body.Soaked(_time.CurTime) || face.Soaked(_time.CurTime))
            TrackDrips(uid);
    }

    /// <summary>Withdraw just the local regions and their drips, preserving any public stain.</summary>
    internal void ClearLocalStains(EntityUid uid)
    {
        if (!_local.Remove(uid))
            return;

        _splash.ForgetDrips(uid);
        if (HasComp<WGCoatingComponent>(uid))
            _changed.Add(uid);
        else
            Release(uid);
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
            var comp = CompOrNull<WGCoatingComponent>(uid);
            var stain = comp?.Visible ?? default;
            var boots = comp?.BootBlood ?? Color.Transparent;
            if (!_local.ContainsKey(uid) && stain.Coverage <= 0 && boots.A <= 0 ||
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
            if (stain.Soaked(_time.CurTime))
                TrackDrips(uid);
            SetStain(stain, shader);
            shader.SetParameter("boot_blood", boots);
            if (_icons.TryGetValue(uid, out var icon))
                SetStain(stain, icon);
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

    private void OnDraw(Entity<SpriteComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id != Pass)
            return;

        var comp = CompOrNull<WGCoatingComponent>(ent.Owner);
        var stain = comp?.Visible ?? default;
        // A picture for other players shows no viewer-only marks.
        (WGStain Body, WGStain Face) marks = default;
        var local = !_genitals.PlainView && _local.TryGetValue(ent.Owner, out marks);
        _placement.PlaceSprite(ent.Owner, args, entitySpace: stain.Impacts != null, localPixels: local);
        if (comp?.BootBlood.A > 0)
            args.Shader.SetParameter("boot_up", args.Sprite.Rotation.RotateVec(Vector2.UnitY));
        SetWetness(stain, args.Shader);
        args.Shader.SetParameter("local_body", marks.Body.Tint.WithAlpha(marks.Body.Coverage));
        args.Shader.SetParameter("local_face", marks.Face.Tint.WithAlpha(marks.Face.Coverage));
        if (!local)
            return;

        var sprite = args.Sprite;
        var angle = _transform.GetWorldRotation(ent.Owner) + (args.Viewport.Eye?.Rotation ?? Angle.Zero);
        var facing = sprite.EnableDirectionOverride ? sprite.DirectionOverride : angle.GetCardinalDir();
        var profile = !HasComp<HumanoidAppearanceComponent>(ent.Owner) ? 0f : facing switch
        {
            Direction.East => 1f,
            Direction.West => -1f,
            Direction.North => 2f,
            _ => 0f,
        };
        args.Shader.SetParameter("profile_dir", profile);
        args.Shader.SetParameter("local_detail", new Vector4(marks.Body.Seed, marks.Face.Seed,
            Wetness(marks.Body), Wetness(marks.Face)));
    }

    private float SecondsLeft(WGStain stain) => stain.WetUntil == TimeSpan.MaxValue
        ? 2f + (float) (60 - _time.CurTime.TotalSeconds % 60)
        : (float) (stain.WetUntil - _time.CurTime).TotalSeconds;

    private float Wetness(WGStain stain) => stain.Finish == WGFinish.Blood
        ? stain.Freshness(_time.CurTime)
        : Math.Clamp(SecondsLeft(stain) / (stain.Finish == WGFinish.Acid ? 1f : 7f), 0f, 1f);

    private void SetWetness(WGStain stain, ShaderInstance shader)
    {
        shader.SetParameter("wet", Wetness(stain));
        shader.SetParameter("phase", Math.Max(0f, SecondsLeft(stain)));
    }

    /// <summary>Sample the item's own layers directly. UI clipping can leave stale pixels in pooled world targets.</summary>
    public ShaderInstance? InventoryShader(EntityUid uid)
    {
        if (!_instances.ContainsKey(uid) || !HasComp<ItemComponent>(uid) ||
            !TryComp<WGCoatingComponent>(uid, out var coat) || coat.Visible.Coverage <= 0 || !TryComp<SpriteComponent>(uid, out var sprite))
            return null;

        if (!_icons.TryGetValue(uid, out var icon))
        {
            icon = _proto.Index<ShaderPrototype>(Pass).InstanceUnique();
            _icons.Add(uid, icon);
            SetStain(coat.Visible, icon);
            icon.SetParameter("local_body", Color.Transparent);
            icon.SetParameter("local_face", Color.Transparent);
            icon.SetParameter("boot_blood", Color.Transparent);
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
