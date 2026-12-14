using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.TrenchWar;
using NUnit.Framework;

namespace Content.Tests._WG.TrenchWar;

/// <summary>How the trench war gathers the players on a world into parties.</summary>
[TestFixture]
public sealed class WGTrenchPartyTest
{
    [Test]
    public void PlayersTogetherAreOneParty()
    {
        var parties = WGTrenchWarSystem.Gather(new List<Vector2> { new(0, 0), new(10, 0), new(20, 5) }, 40f, 3);
        Assert.That(parties, Has.Count.EqualTo(1));
        Assert.That((parties[0] - new Vector2(10f, 5f / 3f)).Length(), Is.LessThan(0.01f), "A party's middle is not the middle of its players.");
    }

    [Test]
    public void PlayersApartAreTheirOwnParties()
    {
        var parties = WGTrenchWarSystem.Gather(new List<Vector2> { new(0, 0), new(200, 0) }, 40f, 3);
        Assert.That(parties, Has.Count.EqualTo(2));
        Assert.That(parties, Does.Contain(new Vector2(0, 0)));
        Assert.That(parties, Does.Contain(new Vector2(200, 0)));
    }

    [Test]
    public void TheLargestPartiesAreKept()
    {
        var players = new List<Vector2> { new(0, 0), new(300, 0), new(302, 0), new(600, 0), new(601, 0), new(602, 0) };
        var parties = WGTrenchWarSystem.Gather(players, 40f, 2);
        Assert.That(parties, Has.Count.EqualTo(2));
        Assert.That((parties[0] - new Vector2(601, 0)).Length(), Is.LessThan(0.01f));
        Assert.That((parties[1] - new Vector2(301, 0)).Length(), Is.LessThan(0.01f));
        Assert.That(WGTrenchWarSystem.Gather(players, 40f, 0), Is.Empty);
    }
}
