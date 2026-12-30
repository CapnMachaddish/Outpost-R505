using Content.Server._WG.Remade.Director;
using Content.Shared._WG.Remade;
using NUnit.Framework;

namespace Content.Tests._WG.Remade;

/// <summary>A wave is sized for the prey and whoever stands with it, not for the whole horde.</summary>
[TestFixture]
public sealed class WGWaveSizeTest
{
    [TestCase(WGMonolithStage.Growth, 1, 2)]
    [TestCase(WGMonolithStage.Growth, 6, 3)]
    [TestCase(WGMonolithStage.Harvest, 1, 3)]
    [TestCase(WGMonolithStage.Harvest, 3, 5)]
    [TestCase(WGMonolithStage.Harvest, 10, 6)]
    [TestCase(WGMonolithStage.Rapture, 1, 4)]
    [TestCase(WGMonolithStage.Rapture, 4, 10)]
    [TestCase(WGMonolithStage.Crescendo, 1, 5)]
    [TestCase(WGMonolithStage.Crescendo, 3, 11)]
    [TestCase(WGMonolithStage.Crescendo, 12, 16)]
    public void AWaveGrowsWithTheCrewAndStopsShortOfTheHorde(WGMonolithStage stage, int crew, int expected)
    {
        Assert.That(WGRemadeDirectorSystem.WaveSize(stage, crew), Is.EqualTo(expected));
        Assert.That(WGRemadeDirectorSystem.WaveSize(stage, crew), Is.LessThanOrEqualTo(WGRemadeDirectorSystem.HordeCap(stage)));
    }

    [Test]
    public void NothingComesBelowGrowth()
    {
        Assert.That(WGRemadeDirectorSystem.WaveSize(WGMonolithStage.Hymn, 5), Is.Zero);
    }
}
