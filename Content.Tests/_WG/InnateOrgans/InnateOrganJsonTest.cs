#pragma warning disable RA0039 // These checks run without a prototype manager.
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.InnateOrgans;
using Content.Shared._WG.Augments;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Body.Part;
using NUnit.Framework;

namespace Content.Tests._WG.InnateOrgans;

/// <summary>How picked organs are stored, and the rules that need no prototypes.</summary>
[TestFixture]
public sealed class InnateOrganJsonTest
{
    [Test]
    public void RoundTripTest()
    {
        var picks = new List<WGOrganPick>
        {
            new("WGVenomGland", new WGAugmentPlace(WGAugmentSlot.LeftArm, 1), new Dictionary<string, string> { ["venom"] = "WGVenomSlow" }),
            new("WGSmallStomach", WGAugmentSlot.Chest),
        };

        Assert.That(WGOrganPick.Same(InnateOrganJson.Deserialize(InnateOrganJson.Serialize(picks)), picks), Is.True);
        Assert.That(InnateOrganJson.Serialize(new List<WGOrganPick>()), Is.Empty);
    }

    [TestCase(null, 0)]
    [TestCase("", 0)]
    [TestCase("{", 0)]
    [TestCase("[]", 0)]
    [TestCase("null", 0)]
    [TestCase("""{"organs":null}""", 0)]
    [TestCase("""{"organs":[null,{"host":"Tail"},{"id":"A"}]}""", 1)]
    [TestCase("""{"v":99,"later":true,"organs":[{"id":"A","host":"Nowhere","settings":{"venom":null}}]}""", 1)]
    public void DamagedColumnTest(string json, int expected)
    {
        var picks = InnateOrganJson.Deserialize(json);
        Assert.That(picks, Has.Count.EqualTo(expected));
        Assert.That(picks.All(pick => pick.Host == WGAugmentSlot.Chest && pick.Settings.Count == 0), Is.True);
    }

    [TestCase(BodyPartType.Head, WGStrike.Bite)]
    [TestCase(BodyPartType.Arm, WGStrike.Claw)]
    [TestCase(BodyPartType.Hand, WGStrike.Claw)]
    [TestCase(BodyPartType.Leg, WGStrike.Kick)]
    [TestCase(BodyPartType.Foot, WGStrike.Kick)]
    [TestCase(BodyPartType.Tail, WGStrike.Sting)]
    [TestCase(BodyPartType.Segment, WGStrike.Sting)]
    [TestCase(BodyPartType.Torso, WGStrike.Skin)]
    public void StrikeTest(BodyPartType part, WGStrike strike)
    {
        Assert.That(InnateOrganRules.StrikeOf(part, false), Is.EqualTo(strike));
        Assert.That(InnateOrganRules.StrikeOf(part, true), Is.EqualTo(strike == WGStrike.Skin ? WGStrike.Sting : strike));
    }
}
