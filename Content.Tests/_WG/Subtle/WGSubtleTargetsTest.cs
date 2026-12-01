using System.Collections.Generic;
using Content.Shared._WG.Subtle;
using NUnit.Framework;

namespace Content.Tests._WG.Subtle;

/// <summary>People of the same name are told apart in the Subtler target list.</summary>
[TestFixture]
[TestOf(typeof(WGSubtleTargets))]
public sealed class WGSubtleTargetsTest
{
    [Test]
    public void NamesAreMadeUnique()
    {
        var taken = new HashSet<string>();
        var names = new List<string>();
        foreach (var name in new[] { "Urist", "Urist", "Mira", "Urist", "Urist (2)" })
        {
            var unique = WGSubtleTargets.UniqueName(name, taken);
            taken.Add(unique);
            names.Add(unique);
        }

        Assert.That(names, Is.EqualTo(new[] { "Urist", "Urist (2)", "Mira", "Urist (3)", "Urist (2) (2)" }));
        Assert.That(names, Is.Unique);
    }

    [Test]
    public void AFreeNameIsKept()
    {
        Assert.That(WGSubtleTargets.UniqueName("Mira", new HashSet<string> { "Urist" }), Is.EqualTo("Mira"));
    }
}
