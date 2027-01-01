using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.MeleeCombat;

/// <summary>
/// The telegraph shader's instances for one overlay, one per wedge drawn in a frame since each carries its own
/// parameters, and the wedge drawing itself.
/// </summary>
public sealed class WGMeleeTelegraphShaders : IDisposable
{
    private static readonly ProtoId<ShaderPrototype> TelegraphShader = "WGMeleeTelegraph";

    /// <summary>Room past a telegraph's reach for its mode mark, in tiles.</summary>
    private const float Margin = 6f / EyeManager.PixelsPerMeter;

    private readonly IPrototypeManager _prototypes;
    private readonly List<ShaderInstance> _shaders = new();
    private int _used;

    public WGMeleeTelegraphShaders(IPrototypeManager prototypes)
    {
        _prototypes = prototypes;
    }

    /// <summary>Frees every instance for reuse; called at the start of a frame.</summary>
    public void Reset()
    {
        _used = 0;
    }

    /// <summary>An instance for the next wedge, with the parameters a kind may leave unset back at their defaults.</summary>
    public ShaderInstance Next()
    {
        if (_used == _shaders.Count)
            _shaders.Add(_prototypes.Index(TelegraphShader).InstanceUnique());

        var shader = _shaders[_used++];
        shader.SetParameter("glint", -1f);
        shader.SetParameter("low_stamina", 0f);
        shader.SetParameter("mode", -1f);
        shader.SetParameter("progress", 0f);
        shader.SetParameter("commit", 0f);
        return shader;
    }

    /// <summary>Draws a wedge of <paramref name="radius"/> tiles and <paramref name="arcDegrees"/> around a facing.</summary>
    public static void Draw(DrawingHandleWorld handle, ShaderInstance shader, Vector2 center, Vector2 facing,
        float arcDegrees, float radius, float time)
    {
        var extent = radius + Margin;
        shader.SetParameter("extent", extent);
        shader.SetParameter("facing", facing);
        shader.SetParameter("half_arc", MathHelper.DegreesToRadians(arcDegrees) / 2f);
        shader.SetParameter("radius", radius);
        shader.SetParameter("time", time);
        handle.UseShader(shader);
        handle.DrawRect(Box2.CenteredAround(center, new Vector2(extent * 2f)), Color.White);
        handle.UseShader(null);
    }

    public void Dispose()
    {
        foreach (var shader in _shaders)
        {
            shader.Dispose();
        }

        _shaders.Clear();
    }
}
