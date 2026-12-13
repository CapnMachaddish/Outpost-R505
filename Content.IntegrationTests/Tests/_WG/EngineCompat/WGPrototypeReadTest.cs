#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>Catches prototypes the server dropped at load, which the engine only logs and the YAML linter misses.</summary>
[TestFixture]
public sealed class WGPrototypeReadTest
{
    /// <summary>Every prototype in Resources/Prototypes of a kind the server loads is indexed, unless the engine holds it abstract.</summary>
    [Test]
    public async Task EveryPrototypeIsRead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var missing = new List<string>();
        var checkedCount = 0;

        await server.WaitAssertion(() =>
        {
            var paths = resources.ContentFindFiles(new ResPath("/Prototypes/"))
                .Where(p => p.Extension == "yml" && !p.Filename.StartsWith('.'));

            foreach (var path in paths)
            {
                using var reader = new StreamReader(resources.ContentFileRead(path), Encoding.UTF8);
                var yaml = new YamlStream();
                yaml.Load(reader);

                foreach (var document in yaml.Documents)
                {
                    if (document.RootNode is not YamlSequenceNode root)
                        continue;

                    foreach (var node in root.OfType<YamlMappingNode>())
                    {
                        if (!node.Children.TryGetValue(new YamlScalarNode("type"), out var typeNode)
                            || typeNode is not YamlScalarNode { Value: { } kindName }
                            || !node.Children.TryGetValue(new YamlScalarNode("id"), out var idNode)
                            || idNode is not YamlScalarNode { Value: { } id })
                            continue;

                        if (prototypes.IsIgnored(kindName) || !prototypes.TryGetKindType(kindName, out var kind))
                            continue;

                        if (prototypes.TryIndex(kind, id, out _))
                        {
                            checkedCount++;
                            continue;
                        }

                        // The engine's mapping says abstract for `abstract: True` and for files content marks abstract.
                        if (prototypes.TryGetMapping(kind, id, out var mapping)
                            && mapping.TryGet<ValueDataNode>("abstract", out var abstractNode)
                            && bool.TryParse(abstractNode.Value, out var isAbstract)
                            && isAbstract)
                            continue;

                        checkedCount++;
                        missing.Add($"{kindName} {id} in {path}");
                    }
                }
            }
        });

        Assert.That(checkedCount, Is.GreaterThan(1000), "Hardly any prototypes were read from Resources/Prototypes.");
        Assert.That(missing, Is.Empty,
            $"{missing.Count} prototypes failed to read and were dropped; the server log names the exception:\n"
            + string.Join("\n", missing.Take(50)));
        await pair.CleanReturnAsync();
    }
}
