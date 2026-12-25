#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.RaceSkrell.Relic;
using Content.Shared._WG.RaceSkrell.Relic;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A Skrell feels the nature of a sealed part, and answers one lock where a player could have.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellRelicSystem))]
public sealed class HearRelicTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSkrellTestRelic
  parent: BaseXenoArtifact
  name: relic
  components:
  - type: XenoArtifact
    isGenerationRequired: false
";

    [Test]
    public async Task EveryEffectFeelsLikeOneThing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var protos = server.ResolveDependency<IPrototypeManager>();
            var natures = new Dictionary<string, int>();
            foreach (var effect in protos.EnumeratePrototypes<WGRelicNaturePrototype>().SelectMany(nature => nature.Effects))
            {
                natures[effect.Id] = natures.GetValueOrDefault(effect.Id) + 1;
            }

            Assert.Multiple(() =>
            {
                foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || pair.IsTestPrototype(proto) || !proto.Components.ContainsKey("XenoArtifactNode"))
                        continue;

                    Assert.That(natures.GetValueOrDefault(proto.ID), Is.EqualTo(1), $"{proto.ID} belongs in one list of Resources/Prototypes/_WG/RaceSkrell/relic.yml");
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OneLockIsAnsweredAndTheRestStayShut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var artifacts = entMan.System<SharedXenoArtifactSystem>();
        var relics = entMan.System<WGSkrellRelicSystem>();

        EntityUid skrell = default, relic = default, first = default, second = default;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            relic = SkrellTestKit.Place(entMan, map, "WGSkrellTestRelic", 2, 1);
            SkrellTestKit.SetWater(entMan, skrell, 900f);

            var artifact = (relic, entMan.GetComponent<XenoArtifactComponent>(relic));
            Assert.That(artifacts.AddNode(artifact, "XenoArtifactEffectGoodFeeling", out var one, false), Is.True);
            Assert.That(artifacts.AddNode(artifact, "XenoArtifactBecomeLamp", out var two, false), Is.True);
            artifacts.AddEdge(artifact, one!.Value, two!.Value);
            first = one.Value;
            second = two.Value;

            Assert.That(relics.GetFeeling(first).Id, Is.EqualTo("wg-relic-feeling-kind"));
            var ear = (skrell, entMan.GetComponent<WGSkrellRelicEarComponent>(skrell));
            Assert.That(relics.TryBegin(ear, relic, second, true), Is.False, "it answers a part that is sealed behind another");
            Assert.That(relics.TryBegin(ear, relic, second, false), Is.False, "it hears a part that is sealed behind another");
            Assert.That(relics.TryBegin(ear, relic, first, true), Is.True);
        });
        await pair.RunSeconds(6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<XenoArtifactUnlockingComponent>(relic), Is.True, "the lock didn't take the answer");
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(749f).Within(3f));
            Assert.That(entMan.System<WGSkrellMindSystem>().CanUse(skrell, WGSkrellPower.AnswerRelic, out _, out _), Is.False, "a second answer at once");
        });
        await pair.RunSeconds(12f);

        await server.WaitAssertion(() =>
        {
            var node = entMan.GetComponent<XenoArtifactNodeComponent>(first);
            Assert.That(node.Locked, Is.False, "the part didn't open");
            Assert.That(entMan.GetComponent<XenoArtifactNodeComponent>(second).Locked, Is.True, "one answer opened two parts");
            Assert.That(entMan.HasComponent<WGSkrellAnsweredRelicComponent>(relic), Is.False);

            artifacts.UpdateNodeResearchValue((first, node));
            var less = node.ResearchValue;
            entMan.RemoveComponent<WGSkrellOpenedNodeComponent>(first);
            artifacts.UpdateNodeResearchValue((first, node));
            Assert.That(less, Is.EqualTo(node.ResearchValue * 0.75f).Within(1f), "the part teaches as much as ever");
        });
        await pair.CleanReturnAsync();
    }
}
