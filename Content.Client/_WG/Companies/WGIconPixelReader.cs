using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Content.Shared._WG.Companies;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.Utility;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._WG.Companies;

/// <summary>
/// Reads the pixels of job icons by drawing each once into a render target of an icon's size and copying that back.
/// Asking a loaded texture for a single pixel copies its whole atlas off the graphics card, hundreds of megabytes each
/// time. It sits at the UI root, since a window's clip would also cut the render target.
/// </summary>
public sealed partial class WGIconPixelReader : Control
{
    private const int Side = WGCompanyPolicy.IconSize;

    [Dependency] private IClyde _clyde = default!;

    private readonly Queue<(Texture Icon, Action<byte[]> Read)> _queue = new();

    public WGIconPixelReader()
    {
        IoCManager.InjectDependencies(this);
    }

    /// <summary>Hands over the icon's top-left corner as raw RGBA, within a few frames.</summary>
    public void Read(Texture icon, Action<byte[]> read)
    {
        _queue.Enqueue((icon, read));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        while (_queue.TryDequeue(out var next))
        {
            Copy(handle, next.Icon, next.Read);
        }
    }

    private void Copy(DrawingHandleScreen handle, Texture icon, Action<byte[]> read)
    {
        var target = _clyde.CreateRenderTarget(new Vector2i(Side, Side),
            new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "wg-icon-pixels");
        var corner = new UIBox2(0, 0, Side, Side);
        handle.RenderInRenderTarget(target, () =>
        {
            handle.SetTransform(Matrix3x2.Identity);
            handle.DrawTextureRectRegion(icon, corner, corner);
        }, Color.Transparent);

        target.CopyPixelsToMemory<Rgba32>(image =>
        {
            var pixels = new byte[WGCompanyPolicy.IconBytes];
            using (image)
            {
                var copied = image.GetPixelSpan();
                for (var i = 0; i < copied.Length && i < Side * Side; i++)
                {
                    // Drawing multiplied the colour by its opacity.
                    if (!CustomMarkingSampling.TryStraightColor(copied[i], out var color))
                        continue;

                    pixels[i * 4] = Channel(color.R);
                    pixels[i * 4 + 1] = Channel(color.G);
                    pixels[i * 4 + 2] = Channel(color.B);
                    pixels[i * 4 + 3] = copied[i].A;
                }
            }

            target.Dispose();
            read(pixels);
        });
    }

    /// <summary>The nearest byte; the colour's own byte properties cut off instead.</summary>
    private static byte Channel(float value)
    {
        return (byte) MathF.Round(value * byte.MaxValue);
    }
}
