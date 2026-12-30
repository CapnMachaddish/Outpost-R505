#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.Clothing;

/// <summary>The punk infoshades' art stays in the middle of its storage cells whichever way the item is turned.</summary>
[TestFixture]
public sealed class PunkInfoShadesStorageTest
{
    private const string Shades = "ClothingEyesPunkInfoShades";

    /// <summary>The storage grid draws sprites and stored offsets at twice their size.</summary>
    private const float StorageScale = 2f;

    /// <summary>How far off the middle the art may be, in screen pixels. One storage cell is 32.</summary>
    private const float Tolerance = 2f;

    [Test]
    public async Task IconIsCentredInEveryRotation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var drawn = new List<(int Degrees, Vector2 Centre, bool Upright)>();

        await client.WaitPost(() =>
        {
            var uid = entMan.Spawn(Shades);
            var item = entMan.GetComponent<ItemComponent>(uid);
            var sprite = entMan.GetComponent<SpriteComponent>(uid);
            var art = FrontArtCentre(client.ResolveDependency<IResourceManager>());

            foreach (var degrees in new[] { 0, 90, 180, 270 })
            {
                // The transforms SpriteSystem.RenderSprite and Clyde's DrawEntity apply for ItemGridPiece's call.
                var icon = Angle.FromDegrees(degrees + item.StoredRotation);
                var entity = Matrix3Helpers.CreateRotation(sprite.NoRotation ? -icon : Angle.Zero);
                var view = Matrix3Helpers.CreateTransform(0f, 0f, -icon.Theta, StorageScale, StorageScale);

                foreach (var layer in sprite.AllLayers.Cast<SpriteComponent.Layer>())
                {
                    var direction = SpriteComponent.Layer.GetDirection(layer.ActualState!.RsiDirections,
                        icon.Reduced().FlipPositive());
                    layer.GetLayerDrawMatrix(direction, out var matrix);
                    matrix = matrix * sprite.LocalMatrix * entity * view;

                    var centre = Vector2.Transform(art, matrix) * EyeManager.PixelsPerMeter;
                    centre += new Vector2(item.StoredOffset.X, -item.StoredOffset.Y) * StorageScale;
                    drawn.Add((degrees, centre, matrix.M22 > 0f));
                }
            }

            entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();

        Assert.Multiple(() =>
        {
            Assert.That(drawn, Has.Count.EqualTo(8), "The frame and its lights should be drawn in all four rotations.");
            foreach (var (degrees, centre, upright) in drawn)
            {
                Assert.That(centre.Length(), Is.LessThanOrEqualTo(Tolerance),
                    $"Turned {degrees} degrees, the art is at {centre} from the middle of its cells.");

                // At 0 and 180 degrees the item is two cells wide and one tall, like the art.
                if (degrees % 180 == 0)
                    Assert.That(upright, Is.True, $"Turned {degrees} degrees, the art is upside down.");
            }
        });
    }

    /// <summary>The middle of the frame's visible pixels in its south view, in tiles from the middle of the image.</summary>
    private static Vector2 FrontArtCentre(IResourceManager resources)
    {
        const int size = EyeManager.PixelsPerMeter;
        using var stream = resources.ContentFileRead(
            new ResPath("/Textures/_NF/Clothing/Eyes/Glasses/punk_glasses.rsi/base_glasses_02.png"));
        using var image = Image.Load<Rgba32>(stream);

        var min = new Vector2(size);
        var max = Vector2.Zero;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (image[x, y].A == 0)
                    continue;

                min = Vector2.Min(min, new Vector2(x, y));
                max = Vector2.Max(max, new Vector2(x + 1, y + 1));
            }
        }

        var centre = (min + max) / 2f - new Vector2(size / 2f);
        return new Vector2(centre.X, -centre.Y) / size;
    }
}
