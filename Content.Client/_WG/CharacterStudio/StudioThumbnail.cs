using Content.Client._WG.CustomMarkings;
using Content.Shared._WG.BodyRig;
using Robust.Client.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._WG.CharacterStudio;

/// <summary>Makes a small picture of a body or a part, in a character's colours and cut to what is drawn.</summary>
public static class StudioThumbnail
{
    /// <summary>Smallest side of the picture, so that a part of a few pixels isn't blown up beyond recognition.</summary>
    private const int MinSide = 16;

    public static OwnedTexture Make(IClyde clyde, BodyRigData body, Color skin, Color eyes)
    {
        var tinted = BodyRigRules.Tint(body, skin, eyes);
        var canvas = body.Canvas;
        var sheet = new byte[BodyRigRules.SheetBytes(canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            BodyRigBaker.Composite(tinted, new List<int>(CustomMarkingSystem.RigOrder(tinted, f)), f, sheet);
            if (StudioBody.Bounds(sheet, canvas, f) is not { } bounds)
                continue;

            // A square around what is drawn, with a pixel to spare, as far as the canvas goes.
            var side = Math.Min(canvas, Math.Max(MinSide, Math.Max(bounds.Width, bounds.Height) + 2));
            using var image = new Image<Rgba32>(side, side);
            Draw(sheet, canvas, f, bounds, image);
            return clyde.LoadTextureFromImage(image, "wg-character-studio-thumbnail");
        }

        using var blank = new Image<Rgba32>(MinSide, MinSide);
        return clyde.LoadTextureFromImage(blank, "wg-character-studio-thumbnail");
    }

    /// <summary>A picture of a body, or of one part of it, from all four sides next to each other.</summary>
    public static OwnedTexture MakeFacings(IClyde clyde, BodyRigData body, int? part, Color skin, Color eyes)
    {
        var tinted = BodyRigRules.Tint(body, skin, eyes);
        var canvas = body.Canvas;
        var sheet = new byte[BodyRigRules.SheetBytes(canvas)];
        var side = MinSide;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var order = part is { } only ? new List<int> { only } : new List<int>(CustomMarkingSystem.RigOrder(tinted, f));
            BodyRigBaker.Composite(tinted, order, f, sheet);
            if (StudioBody.Bounds(sheet, canvas, f) is { } bounds)
                side = Math.Min(canvas, Math.Max(side, Math.Max(bounds.Width, bounds.Height)));
        }

        // Every side at the same scale, with a pixel between them.
        using var image = new Image<Rgba32>((side + 1) * BodyRigRules.Facings - 1, side);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (StudioBody.Bounds(sheet, canvas, f) is { } bounds)
                Draw(sheet, canvas, f, bounds, image, f * (side + 1));
        }

        return clyde.LoadTextureFromImage(image, "wg-character-studio-thumbnail");
    }

    /// <summary>Draws a square of a facing, as high as an image and with a box in its middle where the canvas allows, into it.</summary>
    /// <param name="at">The column of the image it starts at.</param>
    public static void Draw(byte[] sheet, int canvas, int facing, UIBox2i box, Image<Rgba32> image, int at = 0)
    {
        var side = image.Height;
        var left = Math.Clamp(box.Left - (side - box.Width) / 2, 0, canvas - side);
        var top = Math.Clamp(box.Top - (side - box.Height) / 2, 0, canvas - side);
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var i = BodyRigRules.PixelIndex(canvas, facing, left + x, top + y);
                image[at + x, y] = new Rgba32(sheet[i], sheet[i + 1], sheet[i + 2], sheet[i + 3]);
            }
        }
    }
}
