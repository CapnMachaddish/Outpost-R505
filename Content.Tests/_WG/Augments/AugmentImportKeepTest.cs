using System.Collections.Generic;
using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.Tests._WG.Augments;

/// <summary>An imported character keeps the slot's augments, so the import never sells bought ones back.</summary>
[TestFixture]
[TestOf(typeof(HumanoidCharacterProfile))]
public sealed class AugmentImportKeepTest
{
    [Test]
    public void ImportKeepsSlotAugments()
    {
        var slot = HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new("WGAugmentThermalTintEyes", null) })
            .WithAugmentImplants(new[] { new WGAugmentPick("WGAugmentPainEditor") })
            .WithAugmentUnlocks(new ProtoId<WGAugmentPrototype>[] { "WGAugmentThermalTintEyes", "WGAugmentPainEditor" })
            .WithAugmentFound(new ProtoId<WGAugmentPrototype>[] { "WGAugmentPainEditor" });
        var imported = HumanoidCharacterProfile.DefaultWithSpecies("Human");

        var kept = imported.WithAugmentsOf(slot);

        Assert.Multiple(() =>
        {
            Assert.That(kept.Augments, Is.EquivalentTo(slot.Augments));
            Assert.That(kept.AugmentImplants, Is.EquivalentTo(slot.AugmentImplants));
            Assert.That(kept.AugmentUnlocks, Is.EquivalentTo(slot.AugmentUnlocks));
            Assert.That(kept.AugmentFound, Is.EquivalentTo(slot.AugmentFound));
            Assert.That(kept.Augments, Is.Not.SameAs(slot.Augments), "The copy shares the slot's dictionary.");
        });
    }
}
