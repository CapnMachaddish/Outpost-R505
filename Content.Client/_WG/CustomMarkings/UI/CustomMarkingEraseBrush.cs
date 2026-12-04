using System.Numerics;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.CustomMarkings.UI;

/// <summary>
/// What a canvas draws a body's layers with to leave out the pixels a marking erases. In a round the sprite system
/// feeds the erase shader its mask; a canvas draws the layers itself, so it feeds the same shader here: one facing
/// of a mask as a small texture, and a copy of the shader for each size of sprite, set to where the mask lies over
/// a sprite of that size.
/// </summary>
internal sealed class CustomMarkingEraseBrush : IDisposable
{
    /// <summary>A clear rim around the mask: a sprite larger than the body samples it past the mask's edge.</summary>
    private const int Rim = 1;

    private readonly IClyde _clyde;
    private readonly ShaderPrototype _prototype;
    private readonly Dictionary<Vector2i, ShaderInstance> _shaders = new();
    private byte[] _shown = Array.Empty<byte>();
    private int _size = CustomMarkingRules.FrameSize;
    private OwnedTexture? _texture;
    private int _facing = -1;

    public CustomMarkingEraseBrush()
    {
        _clyde = IoCManager.Resolve<IClyde>();
        _prototype = IoCManager.Resolve<IPrototypeManager>().Index(CustomMarkingSystem.EraseShader);
    }

    /// <summary>
    /// Sets what is erased: one facing of a mask. Returns false, leaving nothing to draw with, when the mask
    /// isn't for the canvas or holds nothing of the facing.
    /// </summary>
    /// <param name="size">The size of the canvas the mask is for.</param>
    public bool Set(byte[] mask, int facing, int size)
    {
        if (mask.Length != CustomMarkingRules.EraseBytesFor(size) || !CustomMarkingErase.Any(mask, facing, size))
            return false;

        // The shaders are set to where a mask of the other size lay.
        if (_size != size)
        {
            Dispose();
            _size = size;
        }

        var facingBytes = mask.Length / CustomMarkingRules.Facings;
        var bits = mask.AsSpan(facing * facingBytes, facingBytes);
        if (_texture != null && _facing == facing && bits.SequenceEqual(_shown))
            return true;

        _shown = bits.ToArray();
        _facing = facing;

        var side = size + Rim * 2;
        using var image = new Image<Rgba32>(side, side);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (CustomMarkingErase.Get(mask, facing, x, y, size))
                    image[x + Rim, y + Rim] = new Rgba32(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);
            }
        }

        _texture?.Dispose();
        _texture = _clyde.LoadTextureFromImage(image, "wg-custom-marking-erase");
        foreach (var shader in _shaders.Values)
        {
            shader.SetParameter(CustomMarkingSystem.EraseMaskParameter, _texture);
        }

        return true;
    }

    /// <summary>
    /// The shader to draw a layer's texture with. Sprites are drawn centred on the body, so one of another size
    /// has the mask in its middle. Each size has a shader of its own: what a shader is set to only reaches the
    /// screen when the frame's drawing is sent off, so one shader can't be set differently for two sprites.
    /// </summary>
    public ShaderInstance For(Vector2i size)
    {
        if (_shaders.TryGetValue(size, out var shader))
            return shader;

        shader = _prototype.InstanceUnique();

        // The mask's place in its texture for the corners of the sprite: first the bottom left, then the top
        // right, as a control's quad runs since engine v291. A texture's rows count from the bottom.
        var side = _size + Rim * 2;
        var overX = (size.X - _size) / 2f;
        var overY = (size.Y - _size) / 2f;
        shader.SetParameter(CustomMarkingSystem.EraseUVParameter, new Vector4(
            (Rim - overX) / side,
            (Rim - overY) / side,
            (side - Rim + overX) / side,
            (side - Rim + overY) / side));

        if (_texture != null)
            shader.SetParameter(CustomMarkingSystem.EraseMaskParameter, _texture);

        return _shaders[size] = shader;
    }

    public void Dispose()
    {
        foreach (var shader in _shaders.Values)
        {
            shader.Dispose();
        }

        _shaders.Clear();
        _texture?.Dispose();
        _texture = null;
        _facing = -1;
    }
}
