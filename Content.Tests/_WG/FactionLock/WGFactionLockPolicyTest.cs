#nullable enable

using Content.Shared._WG.FactionLock;
using NUnit.Framework;

namespace Content.Tests._WG.FactionLock;

[TestFixture]
public sealed class WGFactionLockPolicyTest
{
    [TestCase(null, true, null)]
    [TestCase("", true, null)]
    [TestCase("None", true, null)]
    [TestCase("Colonial", false, null)]
    [TestCase("MMC", false, "MMC")]
    [TestCase("TSF", false, "TSF")]
    [TestCase("TSFCivilian", false, "TSF")]
    [TestCase("TSFHighComm", false, "TSF")]
    [TestCase("PDV", false, "PDV")]
    [TestCase("PDVCivilian", false, "PDV")]
    [TestCase("TheViperGroup", false, "TheViperGroup")]
    [TestCase("USSP", false, "USSP")]
    [TestCase("WGAsf", false, "WGAsf")]
    [TestCase("WGUnderground", false, "WGUnderground")]
    public void ClassifiesAssignedCompanies(string? assignedCompany, bool vagrant, string? lockedFaction)
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGFactionLockPolicy.IsVagrant(assignedCompany), Is.EqualTo(vagrant));
            Assert.That(WGFactionLockPolicy.LockedFactionOf(assignedCompany), Is.EqualTo(lockedFaction));
        });
    }

    [Test]
    public void LockedCharacterCanHopToSameFactionAndCiviliansOnly()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "TSF"), Is.True);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "TSFCivilian"), Is.True);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "None"), Is.True);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "Colonial"), Is.True);

            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "MMC"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("MMC", "MMC"), Is.True);
            Assert.That(WGFactionLockPolicy.IsAllowed("MMC", "TSF"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "PDV"), Is.False);

            // USSP and MMC are allies: either lock admits both, and neither admits anyone else.
            Assert.That(WGFactionLockPolicy.IsAllowed("USSP", "MMC"), Is.True);
            Assert.That(WGFactionLockPolicy.IsAllowed("MMC", "USSP"), Is.True);
            Assert.That(WGFactionLockPolicy.IsAllowed("USSP", "TSF"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("MMC", "PDV"), Is.False);
            Assert.That(WGFactionLockPolicy.SameSide("USSP", "MMC"), Is.True);
            Assert.That(WGFactionLockPolicy.SameSide("USSP", "TSF"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "PDVCivilian"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "TheViperGroup"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "USSP"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "WGAsf"), Is.False);
            Assert.That(WGFactionLockPolicy.IsAllowed("TSF", "WGUnderground"), Is.False);

            Assert.That(WGFactionLockPolicy.IsAllowed(null, "PDV"), Is.True);
            Assert.That(WGFactionLockPolicy.IsAllowed("", "WGAsf"), Is.True);
        });
    }
}
