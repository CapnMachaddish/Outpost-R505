using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._WG.WolfChem;

/// <summary>
/// Pax is out of play: no reaction, plant, vendor, loot table or random chemical list gives it. The reagent and the three
/// prototypes made of it stay for admins, and nothing may hand those out either.
/// </summary>
[TestFixture]
public sealed class PaxUnobtainableTest
{
    private static readonly ProtoId<ReagentPrototype> Pax = "Pax";

    /// <summary>Pax and the prototypes made of it.</summary>
    private static readonly HashSet<string> Names = new() { "Pax", "PaxChemistryBottle", "CigarettePax", "ReagentSlimePax" };

    /// <summary>The one field that fills each admin-only prototype.</summary>
    private static readonly HashSet<(string Prototype, string Field)> Allowed = new()
    {
        ("PaxChemistryBottle", "ReagentId"),
        ("CigarettePax", "ReagentId"),
        ("ReagentSlimePax", "bloodReagent"),
    };

    /// <summary>Kinds that only record measurements of items and hand nothing out.</summary>
    private static readonly HashSet<string> Records = new() { "wgBalanceResult" };

    /// <summary>A place in a prototype that names Pax or something made of it.</summary>
    private readonly record struct Mention(string Prototype, string Field, string Name, long Line);

    [Test]
    public async Task NothingGivesPax()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.HasIndex(Pax), Is.True, "the reagent itself stays, for admins and old saves.");

            var sources = new List<string>();
            foreach (var reaction in server.ProtoMan.EnumeratePrototypes<ReactionPrototype>())
            {
                if (reaction.Products.ContainsKey(Pax))
                    sources.Add($"reaction {reaction.ID}");
            }

            var allowed = 0;
            foreach (var path in resources.ContentFindFiles(new ResPath("/Prototypes/")))
            {
                if (path.Extension != "yml")
                    continue;

                var text = resources.ContentFileReadAllText(path);
                // Parsing every file is slow, and the name is in the text whatever the layout.
                if (!text.Contains(Pax.Id))
                    continue;

                foreach (var mention in Mentions(text))
                {
                    if (Allowed.Contains((mention.Prototype, mention.Field)))
                        allowed++;
                    else
                        sources.Add($"{path}:{mention.Line} {mention.Prototype} {mention.Field}: {mention.Name}");
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(sources, Is.Empty, "players can still get Pax");
                Assert.That(allowed, Is.EqualTo(Allowed.Count), "the search no longer finds the fields it should know.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The search reads values, so how the YAML is laid out doesn't matter.</summary>
    [TestCase("- type: a\n  id: B\n  rarePrototypes:\n  - PaxChemistryBottle", "rarePrototypes", TestName = "BlockList")]
    [TestCase("- type: a\n  id: B\n  rarePrototypes: [ Vial, PaxChemistryBottle ]", "rarePrototypes", TestName = "FlowList")]
    [TestCase("- type: a\n  id: B\n  products:\n    Pax: 1", "products", TestName = "BlockKey")]
    [TestCase("- type: a\n  id: B\n  products: { Pax: 1 }", "products", TestName = "FlowKey")]
    [TestCase("- type: a\n  id: B\n  reagents:\n  - ReagentId: Pax\n    Quantity: 5", "ReagentId", TestName = "BlockField")]
    [TestCase("- type: a\n  id: B\n  reagents: [ { ReagentId: \"Pax\", Quantity: 5 } ]", "ReagentId", TestName = "FlowField")]
    [TestCase("- type: a\n  id: B\n  contents:\n  - id: CigarettePax", "id", TestName = "NestedId")]
    [TestCase("- { type: a, id: B, parent: ReagentSlimePax }", "parent", TestName = "FlowPrototype")]
    public void SearchFindsEveryLayout(string yaml, string field)
    {
        var found = Mentions(yaml).Select(mention => (mention.Prototype, mention.Field)).ToList();
        Assert.That(found, Is.EqualTo(new[] { ("B", field) }), "the search missed Pax or found it twice.");
    }

    /// <summary>A prototype's own id and suffix, a comment, a longer name and a balance record are no source.</summary>
    [TestCase("- type: entity\n  id: CigarettePax\n  suffix: Pax", TestName = "OwnName")]
    [TestCase("- type: a\n  id: B\n  items: [ Vial ] # Pax", TestName = "Comment")]
    [TestCase("- type: a\n  id: B\n  items: [ PaxAmericana ]", TestName = "LongerName")]
    [TestCase("- type: wgBalanceResult\n  id: B\n  items: [ PaxChemistryBottle ]", TestName = "BalanceRecord")]
    public void SearchSkipsWhatIsNoSource(string yaml)
    {
        Assert.That(Mentions(yaml), Is.Empty, "the search took something harmless for a source.");
    }

    /// <summary>Every place the prototypes in a file name Pax or something made of it, apart from their own id and suffix.</summary>
    private static List<Mention> Mentions(string yaml)
    {
        var found = new List<Mention>();
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        foreach (var prototype in stream.Documents
                     .Select(document => document.RootNode)
                     .OfType<YamlSequenceNode>()
                     .SelectMany(root => root.OfType<YamlMappingNode>()))
        {
            if (Records.Contains(Value(prototype, "type")))
                continue;

            var id = Value(prototype, "id");
            foreach (var (key, value) in prototype.Children)
            {
                var field = ((YamlScalarNode) key).Value ?? string.Empty;
                if (field is not ("id" or "suffix"))
                    Search(value, id, field, found);
            }
        }

        return found;
    }

    private static string Value(YamlMappingNode prototype, string field)
    {
        return prototype.Children.TryGetValue(new YamlScalarNode(field), out var node) && node is YamlScalarNode { Value: { } value }
            ? value
            : string.Empty;
    }

    private static void Search(YamlNode node, string prototype, string field, List<Mention> found)
    {
        switch (node)
        {
            case YamlScalarNode { Value: { } value } when Names.Contains(value):
                found.Add(new Mention(prototype, field, value, node.Start.Line));
                break;
            case YamlSequenceNode sequence:
                foreach (var child in sequence)
                {
                    Search(child, prototype, field, found);
                }

                break;
            case YamlMappingNode mapping:
                foreach (var (key, child) in mapping.Children)
                {
                    // A key can name it too, as a reaction's products do.
                    Search(key, prototype, field, found);
                    Search(child, prototype, (key as YamlScalarNode)?.Value ?? field, found);
                }

                break;
        }
    }
}
