using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.RenderGuard;

/// <summary>
/// Repairs sprites that can't be drawn. An exception while the world's sprites are drawn loses the whole frame, and
/// the engine (Clyde.DrawEntities) then keeps the sprites it was drawing for every later frame, so one such sprite
/// blacks the screen out until the client restarts, even once its entity is gone.
/// </summary>
public sealed partial class WGRenderGuardSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>How long to wait after a search that found nothing to repair.</summary>
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How often to log that a search found nothing.</summary>
    private static readonly TimeSpan LogInterval = TimeSpan.FromSeconds(10);

    private WGRenderGuardOverlay _overlay = default!;
    private TimeSpan _nextSearch;
    private TimeSpan _nextLog;
    private readonly List<string> _brokenPasses = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpriteComponent, ComponentShutdown>(OnSpriteShutdown);
        _overlays.AddOverlay(_overlay = new WGRenderGuardOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGRenderGuardOverlay>();
    }

    /// <summary>Called before the first frame after one whose sprites weren't all drawn.</summary>
    internal void OnDrawFailed()
    {
        if (_timing.RealTime < _nextSearch)
            return;

        var repaired = Repair();
        if (repaired.Count == 0)
        {
            _nextSearch = _timing.RealTime + SearchInterval;
            if (_timing.RealTime < _nextLog)
                return;

            _nextLog = _timing.RealTime + LogInterval;
            Log.Error("The last frame stopped while sprites were drawn, and none was found that can't be.");
            return;
        }

        Log.Error($"The last frame stopped while sprites were drawn. Repaired: {string.Join("; ", repaired)}.");
    }

    /// <summary>
    /// A sprite deleted between a failed frame and the next is still in the engine's list, where no search finds it, so
    /// whatever could throw comes off it as it goes.
    /// </summary>
    private void OnSpriteShutdown(Entity<SpriteComponent> ent, ref ComponentShutdown args)
    {
        if (!_overlay.Failed)
            return;

        _sprite.ClearPostShaders(ent.Comp);
        foreach (var spriteLayer in ent.Comp.AllLayers)
        {
            if (spriteLayer is not SpriteComponent.Layer layer)
                continue;

            layer.Shader = null;
            layer.ShaderPrototype = null;
            layer.CopyToShaderParameters = null;
        }
    }

    /// <summary>Takes off every sprite what would throw as it is drawn, and says what that was.</summary>
    public List<string> Repair()
    {
        var repaired = new List<string>();
        var query = AllEntityQuery<SpriteComponent>();
        while (query.MoveNext(out var uid, out var sprite))
        {
            RepairPasses((uid, sprite), repaired);
            RepairLayers((uid, sprite), repaired);
        }

        return repaired;
    }

    /// <summary>Removes shader passes whose shader is missing or was disposed.</summary>
    private void RepairPasses(Entity<SpriteComponent> ent, List<string> repaired)
    {
        _brokenPasses.Clear();
        foreach (var pass in _sprite.GetPostShaders(ent.Comp))
        {
            if (pass.Shader is not { Disposed: false })
                _brokenPasses.Add(pass.Id);
        }

        foreach (var id in _brokenPasses)
        {
            _sprite.RemovePostShader(ent.Comp, id);
            repaired.Add($"shader pass {id} on {ToPrettyString(ent.Owner)}");
        }
    }

    /// <summary>Clears disposed shaders off layers, and hides masks for a layer the sprite no longer has.</summary>
    private void RepairLayers(Entity<SpriteComponent> ent, List<string> repaired)
    {
        foreach (var spriteLayer in ent.Comp.AllLayers)
        {
            if (spriteLayer is not SpriteComponent.Layer layer)
                continue;

            if (layer.Shader is { Disposed: true })
            {
                repaired.Add($"shader {layer.ShaderPrototype?.Id} of a layer on {ToPrettyString(ent.Owner)}");
                layer.Shader = null;
                layer.ShaderPrototype = null;
            }

            if (layer.Visible && layer.CopyToShaderParameters is { } copy && !HasLayer(ent, copy.LayerKey))
            {
                repaired.Add($"mask for missing layer {copy.LayerKey} on {ToPrettyString(ent.Owner)}");
                _sprite.LayerSetVisible(layer, false);
            }
        }
    }

    private bool HasLayer(Entity<SpriteComponent> ent, object key)
    {
        return key switch
        {
            Enum layer => _sprite.LayerMapTryGet((ent.Owner, ent.Comp), layer, out _, false),
            string layer => _sprite.LayerMapTryGet((ent.Owner, ent.Comp), layer, out _, false),
            _ => true,
        };
    }
}
