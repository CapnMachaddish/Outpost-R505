using Content.Client._WG.AiSight;
using Content.Client._WG.Stylesheets;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.AiSight;

/// <summary>How the plan of a ship is coloured.</summary>
[TestFixture]
[TestOf(typeof(WGAiPlanMap))]
public sealed class WGAiPlanMapTest
{
    [Test]
    public void WallsStandOutFromTheFloor()
    {
        foreach (var skin in WolfgateSkins.All)
        {
            var (floor, wall) = WGAiPlanMap.Fills(skin);
            Assert.That(Brightness(wall), Is.GreaterThan(Brightness(floor) * 2.5f), $"Walls and floor look alike in {skin.Id}.");
        }
    }

    private static float Brightness(Color color) => 0.2126f * color.R + 0.7152f * color.G + 0.0722f * color.B;
}
