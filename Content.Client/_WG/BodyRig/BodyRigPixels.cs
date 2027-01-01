using Content.Shared._WG.BodyRig;
using Robust.Client.Utility;

namespace Content.Client._WG.BodyRig;

/// <summary>Reads image pixels on the client, through the pixel span the sandbox allows.</summary>
public static class BodyRigPixels
{
    public static readonly BodyRigCodec.PixelReader Read = image =>
    {
        var span = image.GetPixelSpan();
        var pixels = new byte[span.Length * 4];
        for (var p = 0; p < span.Length; p++)
        {
            var pixel = span[p];
            pixels[p * 4] = pixel.R;
            pixels[p * 4 + 1] = pixel.G;
            pixels[p * 4 + 2] = pixel.B;
            pixels[p * 4 + 3] = pixel.A;
        }

        return pixels;
    };
}
