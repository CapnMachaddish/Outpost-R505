using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.CharacterSlots;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.Tests._WG.CharacterSlots;

/// <summary>The character list keeps the player's order, and a copied character brings no money, company or bought augments.</summary>
[TestFixture]
[TestOf(typeof(WGCharacterOrder))]
[TestOf(typeof(WGCharacterCopies))]
public sealed class WGCharacterSlotsTest
{
    [Test]
    public void OrderKeepsUnknownSlotsLast()
    {
        var order = WGCharacterOrder.Parse("4, 1,x,-2,4,9");
        Assert.That(order, Is.EqualTo(new[] { 4, 1, 9 }));
        Assert.That(WGCharacterOrder.Sort(new[] { 0, 1, 2, 4 }, order), Is.EqualTo(new[] { 4, 1, 0, 2 }));

        // Slot 9 belongs to another server and keeps its place in the saved order.
        Assert.That(WGCharacterOrder.Format(WGCharacterOrder.Replace(order, new[] { 2, 4, 1, 0 })), Is.EqualTo("2,4,1,0,9"));
        Assert.That(WGCharacterOrder.Sort(new[] { 1, 0 }, WGCharacterOrder.Parse(string.Empty)), Is.EqualTo(new[] { 0, 1 }));
    }

    [Test]
    public void ReusedSlotGoesLast()
    {
        // The list was never sorted, then its first character is deleted and a new one takes the slot.
        var order = WGCharacterOrder.Complete(new[] { 2, 0, 1 }, WGCharacterOrder.Parse(string.Empty));
        Assert.That(order, Is.EqualTo(new[] { 0, 1, 2 }));
        order.Remove(0);
        Assert.That(WGCharacterOrder.Sort(new[] { 0, 1, 2 }, WGCharacterOrder.Complete(new[] { 1, 2 }, order)), Is.EqualTo(new[] { 1, 2, 0 }));

        // Slot 9 of another server stays where it is.
        Assert.That(WGCharacterOrder.Complete(new[] { 3, 1 }, new[] { 9, 1 }), Is.EqualTo(new[] { 9, 1, 3 }));
    }

    [Test]
    public void CopiesGetAFreeName()
    {
        Assert.That(WGCharacterCopies.FreeName("Ada Vale", new[] { "Ada Vale" }), Is.EqualTo("Ada Vale 2"));
        Assert.That(WGCharacterCopies.FreeName("Ada Vale 2", new[] { "Ada Vale", "ada vale 2" }), Is.EqualTo("Ada Vale 3"));
        Assert.That(WGCharacterCopies.FreeName("Unit 47", new[] { "Unit 47" }), Is.EqualTo("Unit 47 2"));

        var longest = new string('a', HumanoidCharacterProfile.MaxNameLength);
        Assert.That(WGCharacterCopies.FreeName(longest, new[] { longest }), Has.Length.EqualTo(HumanoidCharacterProfile.MaxNameLength));
    }

    [Test]
    public void CopyLeavesMoneyCompanyAndBoughtAugments()
    {
        ProtoId<WGAugmentPrototype> free = "TestFree";
        ProtoId<WGAugmentPrototype> priced = "TestPriced";
        var original = HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithName("Ada Vale")
            .WithBankBalance(5_000_000)
            .WithCompany("TestCompany")
            .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new(priced, null) })
            .WithAugmentImplants(new[] { new WGAugmentPick(free), new WGAugmentPick(priced) })
            .WithAugmentUnlocks(new[] { priced, priced })
            .WithBioAugments("state", 7, 3);

        var copy = WGCharacterCopies.Copy(original, new[] { original.Name }, augment => augment == free);

        Assert.Multiple(() =>
        {
            Assert.That(copy.Name, Is.EqualTo("Ada Vale 2"));
            Assert.That(copy.BankBalance, Is.EqualTo(HumanoidCharacterProfile.DefaultBalance));
            Assert.That(copy.Company, Is.EqualTo("None"));
            Assert.That(copy.Augments, Is.Empty);
            Assert.That(copy.AugmentImplants.Select(pick => pick.Augment), Is.EqualTo(new[] { free }));
            Assert.That(copy.AugmentUnlocks, Is.Empty);
            Assert.That(copy.BioAugments, Is.Empty);
            Assert.That(copy.BankedGoo, Is.Zero);
            Assert.That(copy.Species, Is.EqualTo(original.Species));
            Assert.That(original.BankBalance, Is.EqualTo(5_000_000), "The original keeps its own.");
            Assert.That(original.Company, Is.EqualTo("TestCompany"));
        });
    }
}
