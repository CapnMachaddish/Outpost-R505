using Content.Server._WG.Ghost;
using NUnit.Framework;

namespace Content.Tests._WG.Ghost;

/// <summary>A balance the server couldn't find out is unknown in the ghost menu, and an empty account is not.</summary>
[TestFixture]
public sealed class GhostOrbitBalanceTest
{
    [Test]
    public void AnUnknownBalanceIsNone()
    {
        Assert.That(GhostOrbitSystem.KnownBalance(int.MinValue), Is.Null);
        Assert.That(GhostOrbitSystem.KnownBalance(null), Is.Null);
        Assert.That(GhostOrbitSystem.KnownBalance(0), Is.EqualTo(0));
        Assert.That(GhostOrbitSystem.KnownBalance(-50), Is.EqualTo(-50));
    }
}
