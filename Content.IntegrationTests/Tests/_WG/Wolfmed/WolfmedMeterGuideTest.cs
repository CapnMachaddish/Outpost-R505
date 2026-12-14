#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Wolfmed.Guidebook;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Guidebook;
using NUnit.Framework;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>Open the Medical guide and verify that every meter has an illustrated explanation.</summary>
[TestFixture, TestOf(typeof(WolfmedMeterEmbed))]
public sealed class WolfmedMeterGuideTest : WolfmedGameTest
{
    private static readonly ProtoId<GuideEntryPrototype> Medical = "Medical";
    private static readonly ProtoId<GuideEntryPrototype> Key = "WGWolfmedHealthBars";

    [TestCase("WGWounds")]
    [TestCase("WGWoundTreatment")]
    [TestCase("WGSynthsAndYou")]
    [TestCase("WGWolfmedHealthBars")]
    public async Task PageHasNoInlineErrors(string page)
    {
        await Client.WaitAssertion(() =>
        {
            var root = new Document();
            var parser = Client.ResolveDependency<DocumentParsingManager>();
            Assert.That(parser.TryAddMarkup(root, new ProtoId<GuideEntryPrototype>(page)), Is.True);
            Check(root);
        });

        static void Check(Control item)
        {
            Assert.That(item, Is.Not.TypeOf<GuidebookError>());
            foreach (var child in item.Children)
                Check(child);
        }
    }

    [Test]
    public async Task EveryConditionHasOneIllustratedRow()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.Index(Medical).Children, Does.Contain(Key));
            var root = new Document();
            Assert.That(Client.ResolveDependency<DocumentParsingManager>().TryAddMarkup(root, Key), Is.True);
            var rows = root.GetChild(0).Children.OfType<WolfmedMeterEmbed>().ToArray();
            Assert.That(rows.Select(r => r.Condition), Is.EquivalentTo(Enum.GetValues<WolfmedCondition>()));
            foreach (var row in rows)
            {
                Assert.That(row.GetChild(0), Is.TypeOf<TextureRect>());
                Assert.That(((TextureRect) row.GetChild(0)).Texture, Is.Not.Null);
                Assert.That(row.GetChild(1), Is.TypeOf<RichTextLabel>());
            }
        });
    }
}
