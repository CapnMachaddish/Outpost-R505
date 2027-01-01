using Content.Client._WG.ActionOrder;
using NUnit.Framework;

namespace Content.Tests._WG.ActionOrder;

/// <summary>A remembered action bar keeps the place of actions that come and go.</summary>
[TestFixture]
[TestOf(typeof(WGActionLayout))]
public sealed class ActionLayoutTest
{
    private static readonly string[] None = System.Array.Empty<string>();

    [Test]
    public void LayoutRoundTrips()
    {
        var layout = new WGActionLayout();
        layout.Remember(new[] { "Light@Helmet", "Combat", "Light@Helmet#2" }, new[] { "Wake" });

        var read = WGActionLayout.Parse(layout.Format());

        Assert.That(read.Order, Is.EqualTo(new[] { "Light@Helmet", "Combat", "Light@Helmet#2" }), "the order changed when read back");
        Assert.That(read.Removed, Is.EqualTo(new[] { "Wake" }), "the removed actions changed when read back");
        Assert.That(WGActionLayout.Parse(string.Empty).IsEmpty, "nothing saved is an empty layout");
        Assert.That(new WGActionLayout().Format(), Is.Empty, "an empty layout is saved as nothing");
    }

    [Test]
    public void MissingActionsKeepTheirPlace()
    {
        var layout = WGActionLayout.Parse("First,A,Helmet,Boots,B|");

        layout.Remember(new[] { "B", "A", "New" }, None);

        Assert.That(layout.Order, Is.EqualTo(new[] { "First", "B", "A", "Helmet", "Boots", "New" }), "a missing action lost its place");
    }

    [Test]
    public void ActionTakenOffStaysOffUntilPutBack()
    {
        var layout = WGActionLayout.Parse("A,B,C|");

        layout.Remember(new[] { "A", "C" }, new[] { "B" });
        Assert.That(layout.Order, Is.EqualTo(new[] { "A", "C" }), "the action taken off kept its place");
        Assert.That(layout.Removed, Is.EqualTo(new[] { "B" }), "the action taken off wasn't remembered");

        layout.Remember(new[] { "A" }, None);
        Assert.That(layout.Removed, Is.EqualTo(new[] { "B" }), "an action the player doesn't have now was forgotten");

        layout.Remember(new[] { "B", "A" }, None);
        Assert.That(layout.Removed, Is.Empty, "the action put back still counts as removed");
        Assert.That(layout.Order, Is.EqualTo(new[] { "B", "A", "C" }), "the action put back isn't where it was put");
    }

    [Test]
    public void UnknownItemUsesTheSameActionsPlace()
    {
        var layout = WGActionLayout.Parse("Combat,Light@Helmet,Wake|");

        Assert.That(layout.Rank("Light@Helmet"), Is.EqualTo(1), "a known action has its own place");
        Assert.That(layout.Rank("Light@Lantern"), Is.EqualTo(1), "another item's action goes by the known one");
        Assert.That(layout.Rank("Light@Helmet#2"), Is.EqualTo(1), "a second copy goes by the first");
        Assert.That(layout.Rank("LightOther"), Is.Null, "a different action has no place");
    }
}
