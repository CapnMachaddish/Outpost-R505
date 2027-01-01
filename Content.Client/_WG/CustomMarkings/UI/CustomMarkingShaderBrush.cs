using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.CustomMarkings.UI;

/// <summary>
/// What a canvas draws a body's reshaped layers with, such as a leg marking on digitigrade legs or socks on a custom
/// body. Each has a copy of its layer's shader, as the doll may be drawn elsewhere in the same frame in another facing.
/// </summary>
internal sealed class CustomMarkingShaderBrush : IDisposable
{
    private readonly Dictionary<int, (ShaderInstance Source, ShaderInstance Own)> _shaders = new();
    private readonly List<CustomMarkingShaderFeed> _feeds = new();
    private readonly HashSet<int> _fed = new();
    private readonly List<int> _stale = new();

    /// <summary>Sets the shaders for a body as it is now, in one facing.</summary>
    public void Set(CustomMarkingSystem system, Entity<SpriteComponent?> body, int facing)
    {
        system.GetShaderFeeds(body, facing, _feeds);
        _fed.Clear();
        foreach (var feed in _feeds)
        {
            _fed.Add(feed.Layer);
            if (!_shaders.TryGetValue(feed.Layer, out var shader) || shader.Source != feed.Shader)
            {
                shader.Own?.Dispose();
                _shaders[feed.Layer] = shader = (feed.Shader, feed.Shader.Duplicate());
            }

            shader.Own.SetParameter(feed.Parameter, feed.Sheet);
            if (feed.UVParameter is { } uv)
                shader.Own.SetParameter(uv, feed.UV);
        }

        _stale.Clear();
        foreach (var layer in _shaders.Keys)
        {
            if (!_fed.Contains(layer))
                _stale.Add(layer);
        }

        foreach (var layer in _stale)
        {
            _shaders[layer].Own.Dispose();
            _shaders.Remove(layer);
        }
    }

    /// <summary>The shader to draw a layer with, or null for one that is drawn plainly.</summary>
    public ShaderInstance? For(int layer)
    {
        return _shaders.TryGetValue(layer, out var shader) ? shader.Own : null;
    }

    public void Dispose()
    {
        foreach (var (_, own) in _shaders.Values)
        {
            own.Dispose();
        }

        _shaders.Clear();
    }
}
