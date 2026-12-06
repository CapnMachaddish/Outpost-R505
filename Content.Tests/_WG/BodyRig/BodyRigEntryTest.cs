using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>Which saved bodies the library lists for a character.</summary>
[TestFixture]
[TestOf(typeof(BodyRigEntry))]
public sealed class BodyRigEntryTest
{
    /// <summary>Another character's body is listed only while it is shared, so that it can be stopped and saved over.</summary>
    [Test]
    public void SharedBodiesAreListedForEveryCharacter()
    {
        var everyone = new BodyRigEntry(1, "Everyone", "a");
        var other = new BodyRigEntry(2, "Other", "b", slot: 0);
        var shared = new BodyRigEntry(3, "Shared", "c", slot: 0, published: true);
        Assert.Multiple(() =>
        {
            Assert.That(everyone.ListedFor(1), Is.True);
            Assert.That(other.ListedFor(0), Is.True);
            Assert.That(other.ListedFor(1), Is.False);
            Assert.That(other.ListedFor(null), Is.False);
            Assert.That(shared.ListedFor(1), Is.True);
            Assert.That(shared.OfferedTo(1), Is.False, "Listed, it still isn't offered to wear.");
        });
    }
}
