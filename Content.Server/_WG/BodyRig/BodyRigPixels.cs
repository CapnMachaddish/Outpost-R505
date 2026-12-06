using Content.Shared._WG.BodyRig;

namespace Content.Server._WG.BodyRig;

/// <summary>Reads image pixels on the server, which isn't sandboxed.</summary>
public static class BodyRigPixels
{
    public static readonly BodyRigCodec.PixelReader Read = image =>
    {
        var pixels = new byte[image.Width * image.Height * 4];
        image.CopyPixelDataTo(pixels);
        return pixels;
    };
}
