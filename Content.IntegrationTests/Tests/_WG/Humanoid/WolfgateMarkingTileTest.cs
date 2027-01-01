#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Client._WG.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Humanoid;

/// <summary>
/// A marking tile is as wide as the picker's grid assumes whatever the size of the marking's sprites, so a body part
/// with oversized sprites, such as the 64 px naga tails, does not push the grid past the picker's edge.
/// </summary>
[TestFixture]
[TestOf(typeof(WolfgateMarkingTile))]
public sealed class WolfgateMarkingTileTest
{
    [Test]
    public async Task TilesFitTheGridTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var wide = new List<string>();
        var count = 0;

        await client.WaitPost(() =>
        {
            foreach (var marking in client.ResolveDependency<MarkingManager>().Markings.Values)
            {
                var tile = new WolfgateMarkingTile(marking.ID, marking.ID, marking.Sprites, Direction.South);
                tile.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
                count++;
                if (tile.DesiredSize.X > WolfgateMarkingTile.TileWidth)
                    wide.Add($"{marking.ID} ({tile.DesiredSize.X})");
            }
        });

        Assert.That(count, Is.GreaterThan(0));
        Assert.That(wide, Is.Empty, "tiles wider than the grid's columns");
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A long name stays wrapped at the tile's width when a parent measures it again at a wider width without
    /// arranging it again, as the picker's scroll container does.
    /// </summary>
    [Test]
    public async Task NameStaysWrappedAfterWideMeasureTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            const string name = "Shark Akula Countershading Pattern (Chest)";
            var tile = new WolfgateMarkingTile(null, name, null, Direction.South);
            var caption = FindCaption(tile);
            var rect = UIBox2.FromDimensions(Vector2.Zero, new Vector2(WolfgateMarkingTile.TileWidth - 4, 96));

            tile.Measure(new Vector2(1700, float.PositiveInfinity));
            tile.Arrange(rect);
            var wrapped = caption.Lines;
            Assert.That(wrapped.Second.Trim(), Is.Not.Empty, "A long name takes the second line.");

            tile.Measure(new Vector2(1600, float.PositiveInfinity));
            tile.Arrange(rect);
            Assert.That(caption.Lines, Is.EqualTo(wrapped), "A wider measure without a new arrange keeps the wrap.");
        });

        await pair.CleanReturnAsync();
    }

    private static WolfgateTileCaption FindCaption(Control root) =>
        FindCaptionOrNull(root) ?? throw new AssertionException("The tile has no caption.");

    private static WolfgateTileCaption? FindCaptionOrNull(Control root)
    {
        foreach (var child in root.Children)
        {
            if (child is WolfgateTileCaption caption)
                return caption;
            if (FindCaptionOrNull(child) is { } found)
                return found;
        }

        return null;
    }
}
