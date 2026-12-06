#nullable enable
using Content.Client._WG.Xenonids.Vision;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Vision;
using Content.Shared.Overlays;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Xeno vision reports from the 2026-12-05 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1205XenoVisionTest
{
    /// <summary>#1716: every xeno sees through walls with its night vision on, and humans don't.</summary>
    [Test]
    public async Task XenosHaveXenoVisionTest()
    {
        // A disconnected client has its entity systems shut down, so the overlay is only there while connected.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var xenos = 0;
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryGetComponent<XenoComponent>(out _, factory))
                        continue;

                    xenos++;
                    Assert.That(proto.TryGetComponent<WGXenoVisionComponent>(out _, factory), Is.True,
                        $"{proto.ID} is a xeno without xeno vision.");
                    Assert.That(proto.TryGetComponent<NightVisionComponent>(out _, factory), Is.True,
                        $"{proto.ID} is a xeno without the night vision its xeno vision runs on.");
                }

                Assert.That(xenos, Is.GreaterThan(0), "no xeno prototypes found.");

                var human = server.ProtoMan.Index<EntityPrototype>("MobHuman");
                Assert.That(human.TryGetComponent<WGXenoVisionComponent>(out _, factory), Is.False,
                    "humans see through walls like xenos.");
            });
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(client.ResolveDependency<IOverlayManager>().HasOverlay<WGXenoVisionOverlay>(), Is.True,
                "the client has no xeno vision overlay.");
        });

        await pair.CleanReturnAsync();
    }
}
