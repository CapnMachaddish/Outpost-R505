using System.Collections.Generic;
using Content.Server._WG.Contracts;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Contracts;

/// <summary>A den is set down where what it breeds has somewhere to come out.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class WGContractDenRoomTest
{
    [Test]
    public void ClosetsAreLeftForRooms()
    {
        var closet = new Vector2i(10, 10);
        var tiles = Room(0, 0, 3, 3);
        tiles.Add(closet);

        var roomy = WGContractSystem.Roomiest(tiles, new HashSet<Vector2i>(tiles));
        Assert.That(roomy, Does.Not.Contain(closet));
        Assert.That(roomy, Has.Count.EqualTo(9), "Any tile of an open room will do.");
    }

    [Test]
    public void TheRoomiestIsTakenWithNoRoom()
    {
        var closet = new Vector2i(10, 10);
        var tiles = Room(0, 0, 3, 1);
        tiles.Add(closet);

        Assert.That(WGContractSystem.Roomiest(tiles, new HashSet<Vector2i>(tiles)), Is.EqualTo(new[] { new Vector2i(1, 0) }));
        Assert.That(WGContractSystem.Roomiest(new List<Vector2i> { closet }, new HashSet<Vector2i> { closet }), Is.EqualTo(new[] { closet }));
    }

    private static List<Vector2i> Room(int left, int bottom, int width, int height)
    {
        var tiles = new List<Vector2i>();
        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
            tiles.Add(new Vector2i(left + x, bottom + y));

        return tiles;
    }
}